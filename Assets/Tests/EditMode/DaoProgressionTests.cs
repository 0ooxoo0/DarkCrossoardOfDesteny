using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Понятная прогрессия Дао и скиллов: статусы изучения, стартовые узлы,
/// подсказки про очки/семена, фильтр экспериментальных эффектов и тексты без «Промт B».
/// </summary>
public class DaoProgressionTests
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

    private TechniqueData MakeTechnique(string id, DaoType dao, int rank = 1, int requiredDaoLevel = 1,
        int requiredRealmIndex = 0, int unlockCost = 1, bool starter = false)
    {
        var technique = Track(ScriptableObject.CreateInstance<TechniqueData>());
        technique.Setup(id, "Техника " + id, string.Empty, "Описание " + id, dao,
            TechniqueKind.Active, rank, requiredDaoLevel, requiredRealmIndex, 10, 5f, 20, null, null, null);
        technique.SetTree(unlockCost, new string[0], starter);
        return technique;
    }

    private DaoSystem MakeDao(out CultivationSystem cultivation, params TechniqueData[] swordTechniques)
    {
        var cultivationHost = Track(new GameObject("ProgressionCultivation"));
        cultivation = cultivationHost.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);

        var host = Track(new GameObject("ProgressionDaoHost"));
        DaoSystem dao = host.AddComponent<DaoSystem>();
        var swordPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        swordPath.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>(swordTechniques));
        var firePath = Track(ScriptableObject.CreateInstance<DaoPath>());
        firePath.Setup(DaoType.Fire, "Путь Огня", string.Empty, string.Empty, Color.red, 4, null,
            new List<TechniqueData>());
        dao.Initialize(new List<DaoPath> { swordPath, firePath }, cultivation, true,
            new List<DaoType> { DaoType.Sword }, 10, 1);
        return dao;
    }

    [Test]
    public void DescribeTechnique_ShowsLearnedAvailableAndBlockedStatuses()
    {
        TechniqueData free = MakeTechnique("sword_1", DaoType.Sword, unlockCost: 0, starter: true);
        TechniqueData paid = MakeTechnique("sword_2", DaoType.Sword, rank: 2, unlockCost: 2);
        TechniqueData locked = MakeTechnique("sword_3", DaoType.Sword, rank: 3, requiredDaoLevel: 4,
            requiredRealmIndex: 1, unlockCost: 4);
        DaoSystem dao = MakeDao(out _, free, paid, locked);

        DaoTechniqueStatus freeStatus = DaoProgressionModel.DescribeTechnique(dao, free);
        Assert.That(freeStatus.Tone, Is.EqualTo(DaoTechniqueTone.Available));
        Assert.That(freeStatus.CanLearn, Is.True);
        Assert.That(freeStatus.Text, Does.Contain("бесплатно"));
        Assert.That(dao.TryUnlockTechnique(free), Is.True, "Стартовый узел изучается без очков.");

        // Дадим очки на sword_2 (10 очков = уровень 2 и хватает на цену 2), но не на sword_3.
        dao.AddPoints(DaoType.Sword, 10);

        DaoTechniqueStatus paidStatus = DaoProgressionModel.DescribeTechnique(dao, paid);
        Assert.That(paidStatus.Tone, Is.EqualTo(DaoTechniqueTone.Available));
        Assert.That(paidStatus.CanLearn, Is.True);
        Assert.That(paidStatus.Text, Does.Contain("Доступно"));
        Assert.That(paidStatus.Text, Does.Contain("2 очк."));

        Assert.That(dao.TryUnlockTechnique(paid), Is.True);
        DaoTechniqueStatus learnedStatus = DaoProgressionModel.DescribeTechnique(dao, paid);
        Assert.That(learnedStatus.Learned, Is.True);
        Assert.That(learnedStatus.Tone, Is.EqualTo(DaoTechniqueTone.Learned));
        Assert.That(learnedStatus.Text, Is.EqualTo("Изучено"));
        Assert.That(learnedStatus.CanLearn, Is.False);

        DaoTechniqueStatus lockedStatus = DaoProgressionModel.DescribeTechnique(dao, locked);
        Assert.That(lockedStatus.Tone, Is.EqualTo(DaoTechniqueTone.Locked));
        Assert.That(lockedStatus.CanLearn, Is.False);
        Assert.That(lockedStatus.Text, Does.Contain("уровень"));

        TechniqueData fireFree = MakeTechnique("fire_1", DaoType.Fire, unlockCost: 1);
        DaoTechniqueStatus closedDao = DaoProgressionModel.DescribeTechnique(dao, fireFree);
        Assert.That(closedDao.Tone, Is.EqualTo(DaoTechniqueTone.Locked));
        Assert.That(closedDao.Text, Does.Contain("не открыт"));
    }

    [Test]
    public void StarterTechnique_StatusAvailableFree_AndClosedPathHasSeedHint()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, unlockCost: 0, starter: true);
        DaoSystem dao = MakeDao(out _, sword1);

        DaoTechniqueStatus status = DaoProgressionModel.DescribeTechnique(dao, sword1);
        Assert.That(status.Tone, Is.EqualTo(DaoTechniqueTone.Available));
        Assert.That(status.CanLearn, Is.True);
        Assert.That(status.Text, Does.Contain("бесплатно"));

        string fireHint = DaoProgressionModel.GetSeedUnlockHint(DaoType.Fire);
        Assert.That(fireHint, Does.Contain("Семя Дао Огня"));
        Assert.That(fireHint, Does.Contain("Лавка Знамений"));
        Assert.That(fireHint, Does.Contain("60"));
        Assert.That(fireHint.ToLowerInvariant(), Does.Contain("инвентар"));
        Assert.That(DaoProgressionModel.GetSeedUnlockHint(DaoType.Body), Does.Contain("Семя Дао Тела"));
        Assert.That(DaoProgressionModel.GetSeedUnlockHint(DaoType.Thunder), Does.Contain("Семя Дао Грома"));
    }

    [Test]
    public void ExperimentalTreeEffects_AreFiltered_AndDetected()
    {
        TechniqueData real = MakeTechnique("sword_1", DaoType.Sword, unlockCost: 0, starter: true);
        TechniqueData tree = MakeTechnique("Tree_FihtEffect_Slash_Blue.prefab", DaoType.Sword, unlockCost: 0, starter: true);
        Assert.That(DaoProgressionModel.IsExperimentalTechnique(real), Is.False);
        Assert.That(DaoProgressionModel.IsExperimentalTechnique(tree), Is.True);
        Assert.That(DaoProgressionModel.IsExperimentalTechnique(null), Is.False);
    }

    [Test]
    public void TreeHeader_ShowsFreePointsAndMeditationHint_AndClosedPathSeedHint()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, unlockCost: 0, starter: true);
        DaoSystem dao = MakeDao(out _, sword1);
        dao.AddPoints(DaoType.Sword, 5);

        string header = DaoProgressionModel.DescribeTreeHeader(dao, DaoType.Sword, 3);
        Assert.That(header, Does.Contain("Путь Меча"));
        Assert.That(header, Does.Contain("свободно очков: 5"));
        Assert.That(header, Does.Contain("Медитация (B)"));
        Assert.That(header, Does.Contain("×2"));

        string closedHeader = DaoProgressionModel.DescribeTreeHeader(dao, DaoType.Fire, 0);
        Assert.That(closedHeader, Does.Contain("Путь закрыт"));
        Assert.That(closedHeader, Does.Contain("Семя Дао Огня"));

        Assert.That(DaoProgressionModel.DescribeActiveDaoHint(dao, DaoType.Sword), Is.EqualTo("Активный путь"));
        Assert.That(DaoProgressionModel.DescribeActiveDaoHint(dao, DaoType.Fire), Does.Contain("Семя Дао Огня"));
    }

    [Test]
    public void RestoreAssignments_KeepsLegacyUnlearnedSlot()
    {
        TechniqueData legacy = MakeTechnique("legacy_unlearned", DaoType.Sword);
        DaoSystem dao = MakeDao(out _, legacy);
        var host = Track(new GameObject("LegacySlotHost"));
        AbilitySystem system = host.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge = host.AddComponent<CultivationAbilityBridge>();
        bridge.Initialize(dao, null, system);

        Assert.That(bridge.AssignTechnique(legacy, 3), Is.False,
            "Новое назначение неизученной техники запрещено.");
        Assert.That(bridge.RestoreAssignments(new[] { "legacy_unlearned", "" }), Is.EqualTo(1),
            "Старый сейв с назначенной, но не изученной техникой не теряет слот.");
        Assert.That(bridge.GetAssignedTechnique(3), Is.EqualTo(legacy));
    }

    [Test]
    public void SeedShopRows_ExposeHintAndPurchaseMessage()
    {
        RetentionConfig config = Track(RetentionConfig.CreateDefault());
        RetentionShopEntryConfig seed = config.FindShopEntry("seed_fire");
        Assert.That(seed, Is.Not.Null);
        Assert.That(RetentionPanelModel.IsSeedEntry(seed), Is.True);
        Assert.That(RetentionPanelModel.IsSeedEntry(config.FindShopEntry("herb_mortal")), Is.False);
        Assert.That(RetentionPanelModel.SeedUsageHint, Does.Contain("навсегда"));
        Assert.That(RetentionPanelModel.SeedUsageHint.ToLowerInvariant(), Does.Contain("инвентар"));

        string message = RetentionPanelModel.FormatSeedPurchaseMessage(seed, true);
        Assert.That(message, Does.Contain("Семя"));
        Assert.That(message.ToLowerInvariant(), Does.Contain("инвентар"));
        Assert.That(RetentionPanelModel.FormatSeedPurchaseMessage(seed, false), Is.Null);
        Assert.That(RetentionPanelModel.FormatSeedPurchaseMessage(config.FindShopEntry("herb_mortal"), true), Is.Null);
    }

    [Test]
    public void UserFacingDaoTexts_DoNotContainDeveloperPrompt()
    {
        string uiSource = File.ReadAllText(Path.Combine(Application.dataPath,
            "Scripts/Cultivation/Runtime/UI/CultivationUI.cs"));
        Assert.That(uiSource, Does.Not.Contain("Промт B"));
        Assert.That(DaoProgressionModel.GetSeedUnlockHint(DaoType.Fire), Does.Not.Contain("Промт"));
        Assert.That(DaoProgressionModel.PointsHint, Does.Not.Contain("Промт"));
    }
}
