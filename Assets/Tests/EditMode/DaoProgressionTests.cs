using System.Collections.Generic;
using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Понятная прогрессия Дао и скиллов: статусы изучения, стартовые узлы,
/// подсказки про очки/семена, фильтр экспериментальных эффектов и чистые тексты UI.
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
    public void MeditationProgress_ShowsLiveRatesGoalsAndSession()
    {
        var input = new MeditationProgressInput
        {
            ExperienceQi = 40,
            ExperienceToNext = 100,
            HasActiveDao = true,
            DaoName = "Путь Меча",
            DaoTotalPoints = 14,
            DaoFreePoints = 12,
            DaoLevel = 2,
            DaoIntoLevel = 4,
            DaoPointsPerLevel = 10,
            Comprehension = 3,
            ComprehensionFraction = 0.5f,
            XpPerSecond = 15f,
            DaoPerSecond = 2f,
            QiPerSecond = 6f,
            ComprehensionPerMinute = 3f,
            SessionExperience = 40,
            SessionDaoPoints = 6,
            SessionComprehension = 1,
            SessionQi = 24,
            IsMeditating = true,
            IsSafeZone = true,
            Multiplier = 2f,
            AnyFreeDaoPoints = true
        };

        MeditationProgressSnapshot snapshot = MeditationProgressModel.Build(input);

        Assert.That(snapshot.ExperienceLine, Does.Contain("40 / 100"));
        Assert.That(snapshot.ExperienceLine, Does.Contain("+15/с"));
        Assert.That(snapshot.ExperienceLine, Does.Contain("до следующей ступени"));
        Assert.That(snapshot.ExperienceLine, Does.Contain("~4 с"));
        Assert.That(snapshot.Experience01, Is.EqualTo(0.4f).Within(0.001f));

        Assert.That(snapshot.DaoLine, Does.Contain("Путь Меча"));
        Assert.That(snapshot.DaoLine, Does.Contain("всего 14"));
        Assert.That(snapshot.DaoLine, Does.Contain("уровень 2"));
        Assert.That(snapshot.DaoLine, Does.Contain("свободно 12"));
        Assert.That(snapshot.DaoLine, Does.Contain("до следующего уровня"));
        Assert.That(snapshot.DaoLine, Does.Contain("~3 с"));
        Assert.That(snapshot.Dao01, Is.EqualTo(0.4f).Within(0.001f));

        Assert.That(snapshot.ComprehensionLine, Does.Contain("Прозрение: 3"));
        Assert.That(snapshot.ComprehensionLine, Does.Contain("+0.05/с"));
        Assert.That(snapshot.ComprehensionLine, Does.Contain("до +1"));
        Assert.That(snapshot.ComprehensionLine, Does.Contain("~10 с"));

        Assert.That(snapshot.RateLine, Does.Contain("+15 XP/с"));
        Assert.That(snapshot.RateLine, Does.Contain("+2 Дао/с"));
        Assert.That(snapshot.RateLine, Does.Contain("Прозрение +3/мин"));
        Assert.That(snapshot.RateLine, Does.Contain("Ци +6/с"));

        Assert.That(snapshot.SessionLine, Does.Contain("опыт +40"));
        Assert.That(snapshot.SessionLine, Does.Contain("Дао +6"));
        Assert.That(snapshot.SessionLine, Does.Contain("Прозрение +1"));
        Assert.That(snapshot.SessionLine, Does.Contain("Ци +24"));

        Assert.That(snapshot.PointsHintLine, Does.Contain("Доступны очки Дао"));
        Assert.That(snapshot.ZoneLine, Does.Contain("У Алтаря"));
        Assert.That(snapshot.ZoneLine, Does.Contain("×2.0"));
        Assert.That(snapshot.ZoneLine, Does.Contain("без штрафа"));
        Assert.That(snapshot.ExperienceCapped, Is.False);
        Assert.That(snapshot.ShowOpenCultivationButton, Is.False);
    }

    [Test]
    public void MeditationProgress_AtCap_ShowsBreakthroughBannerAndButton()
    {
        var input = new MeditationProgressInput
        {
            ExperienceQi = 100,
            ExperienceToNext = 100,
            CanBreakthrough = true,
            HasActiveDao = true,
            DaoName = "Путь Меча",
            DaoTotalPoints = 10,
            DaoFreePoints = 10,
            DaoLevel = 2,
            DaoIntoLevel = 0,
            DaoPointsPerLevel = 10,
            XpPerSecond = 15f,
            DaoPerSecond = 2f,
            QiPerSecond = 6f,
            IsMeditating = true,
            IsSafeZone = false,
            Multiplier = 1f
        };

        MeditationProgressSnapshot snapshot = MeditationProgressModel.Build(input);
        Assert.That(snapshot.ExperienceCapped, Is.True);
        Assert.That(snapshot.ShowOpenCultivationButton, Is.True);
        Assert.That(snapshot.ExperienceLine, Does.Contain("ступень заполнена"));
        Assert.That(snapshot.NextStepLine, Does.Contain("Опыт ступени заполнен"));
        Assert.That(snapshot.NextStepLine, Does.Contain("Прорыв"));
        Assert.That(snapshot.ZoneLine, Does.Contain("Срыв Ци"));
        Assert.That(snapshot.Experience01, Is.EqualTo(1f).Within(0.001f));

        input.AtMaxStage = true;
        MeditationProgressSnapshot max = MeditationProgressModel.Build(input);
        Assert.That(max.ExperienceCapped, Is.False);
        Assert.That(max.ShowOpenCultivationButton, Is.False);
        Assert.That(max.NextStepLine, Does.Contain("предел"));
    }

    [Test]
    public void InterruptionMessage_HasNumbersAndAltarAdvice_NoTornado()
    {
        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        MeditationRiskConfig risk = config.MeditationRisk;
        Assert.That(risk, Is.Not.Null);
        CultivationFailureStage stage = risk.GetStage(1);
        Assert.That(stage, Is.Not.Null);

        string message = MeditationProgressModel.FormatInterruptionMessage(stage, 15);
        Assert.That(message, Does.Contain("Медитация прервана"));
        Assert.That(message, Does.Contain("15% опыта сессии"));
        Assert.That(message, Does.Contain("Срыв Ци 30 с"));
        Assert.That(message, Does.Contain("реген Ци −25%"));
        Assert.That(message, Does.Contain("урон −10%"));
        Assert.That(message, Does.Contain("HP −10%"));
        Assert.That(message, Does.Contain("медитация недоступна 5 с"));
        Assert.That(message, Does.Contain("Совет: медитируйте у Алтаря"));
        Assert.That(message, Does.Contain("×2"));
        Assert.That(message, Does.Contain("без штрафа"));
        Assert.That(message.ToLowerInvariant(), Does.Not.Contain("торнадо"));
    }

    [Test]
    public void QiSurgeVfx_IsNotBlueTornado()
    {
        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.VfxConfig, Is.Not.Null);
        GameObject surge = config.VfxConfig.QiSurgePrefab;
        if (surge != null)
        {
            string path = UnityEditor.AssetDatabase.GetAssetPath(surge);
            Assert.That(path, Does.Not.Contain("Blue Tornado"));
        }
        else
        {
            Assert.That(surge, Is.Null, "«Буря» Blue Tornado убрана из конфига.");
        }
    }

    [Test]
    public void MeditationController_BlockedEnterReason_AndCapTickKeepsDaoAndComprehension()
    {
        CultivationConfig config = CultivationConfig.Load();
        MeditationRiskConfig risk = config.MeditationRisk;

        var host = Track(new GameObject("MeditationProbe"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);

        QiComponent qi = host.AddComponent<QiComponent>();
        qi.Configure(100f, 1f, true);
        qi.SetCurrent(50f);

        DaoSystem dao = host.AddComponent<DaoSystem>();
        var swordPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        swordPath.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 20, null,
            new List<TechniqueData>());
        dao.Initialize(new List<DaoPath> { swordPath }, cultivation, true,
            new List<DaoType> { DaoType.Sword }, 10, 1);

        CultivationDebuffController debuffs = host.AddComponent<CultivationDebuffController>();
        debuffs.Initialize(risk, cultivation, qi);
        MeditationConsequenceService consequences = host.AddComponent<MeditationConsequenceService>();
        consequences.Initialize(risk, debuffs, cultivation);

        MeditationController meditation = host.AddComponent<MeditationController>();
        meditation.Initialize(cultivation, dao, qi, 1f, 15, 2, 6f, 3f);
        meditation.InitializeRisk(risk, debuffs, consequences, null);

        debuffs.Apply(risk.GetStage(1), 1);
        Assert.That(meditation.EnterMeditation(out string blockedReason), Is.False);
        Assert.That(blockedReason, Does.Contain("недоступна"));
        Assert.That(meditation.LastBlockReason, Is.EqualTo(blockedReason));
        Assert.That(meditation.IsMeditating, Is.False);

        debuffs.ClearAll();

        // Опыт ступени уже на максимуме: медитация обязана продолжать копить Дао и Прозрение.
        cultivation.SetExperienceQi(cultivation.ExperienceQiToNextStageInt);
        Assert.That(meditation.EnterMeditation(out string okReason), Is.True, okReason);
        for (int i = 0; i < 21; i++) meditation.ApplyTickForTests();
        meditation.RestoreQiForTests(10f);

        Assert.That(cultivation.ExperienceQi, Is.EqualTo(cultivation.ExperienceQiToNextStageInt));
        Assert.That(dao.GetPoints(DaoType.Sword), Is.EqualTo(42), "21 тик × 2 очка Дао.");
        Assert.That(meditation.Session.AccumulatedDaoPoints, Is.EqualTo(42));
        Assert.That(meditation.Session.AccumulatedExperience, Is.EqualTo(0),
            "При полном опыте переполнение не записывается как полученный опыт.");
        Assert.That(cultivation.Comprehension, Is.EqualTo(1), "Прозрение копится непрерывно: 21 × 0.05 = +1.");
        Assert.That(meditation.Session.AccumulatedComprehension, Is.EqualTo(1));
        Assert.That(meditation.Session.AccumulatedQi, Is.GreaterThan(0), "Ци за сессию учитывается.");

        meditation.ExitMeditation();
    }

    [Test]
    public void MeditationConsequences_SafeZone_ProtectsDamageThreatManual_UnsafeStillPenalizes()
    {
        CultivationConfig config = CultivationConfig.Load();
        MeditationRiskConfig risk = config.MeditationRisk;
        Assert.That(risk, Is.Not.Null);

        var host = Track(new GameObject("MeditationSafeZoneProbe"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);

        QiComponent qi = host.AddComponent<QiComponent>();
        qi.Configure(100f, 1f, true);
        DaoSystem dao = host.AddComponent<DaoSystem>();
        var path = Track(ScriptableObject.CreateInstance<DaoPath>());
        path.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>());
        dao.Initialize(new List<DaoPath> { path }, cultivation, true,
            new List<DaoType> { DaoType.Sword }, 10, 1);

        CultivationDebuffController debuffs = host.AddComponent<CultivationDebuffController>();
        debuffs.Initialize(risk, cultivation, qi);
        MeditationConsequenceService consequences = host.AddComponent<MeditationConsequenceService>();
        consequences.Initialize(risk, debuffs, cultivation);

        MeditationController meditation = host.AddComponent<MeditationController>();
        meditation.Initialize(cultivation, dao, qi, 1f, 15, 2, 6f, 3f);
        meditation.InitializeRisk(risk, debuffs, consequences, null);

        cultivation.SetExperienceQi(50);
        var session = new MeditationSession();
        session.Start(true);
        session.AddExperience(20);

        // Прямой вызов сервиса: в безопасной зоне урон/угроза/ручная остановка не наказываются.
        for (int i = 0; i < 3; i++)
        {
            MeditationInterruptionReason caseReason = i == 0 ? MeditationInterruptionReason.Damage
                : i == 1 ? MeditationInterruptionReason.Threat : MeditationInterruptionReason.Manual;
            consequences.Apply(caseReason, session, true);
            Assert.That(consequences.LastResult.Applied, Is.False, "Safe zone: " + caseReason);
            Assert.That(consequences.LastResult.Severity, Is.EqualTo(0));
            Assert.That(consequences.LastResult.LostExperience, Is.EqualTo(0));
            Assert.That(consequences.LastResult.Message, Does.Contain("безопасная зона Алтаря"));
        }
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(50), "Опыт не теряется в безопасной зоне.");
        Assert.That(debuffs.Active.Count, Is.EqualTo(0), "Дебаф не накладывается.");
        Assert.That(debuffs.IsMeditationBlocked, Is.False, "Блок медитации не включается.");

        // Контроллер у Алтаря: укус/урон — мягкий выход с тостом, без штрафа.
        var zoneHost = Track(new GameObject("MeditationSafeZoneTrigger"));
        zoneHost.AddComponent<BoxCollider>();
        MeditationZone zone = zoneHost.AddComponent<MeditationZone>();
        meditation.RegisterZone(zone);
        Assert.That(meditation.IsInSafeZone, Is.True);

        Assert.That(meditation.EnterMeditation(out string reason), Is.True, reason);
        meditation.ApplyTickForTests();
        int beforeSafeInterrupt = cultivation.ExperienceQi;
        Assert.That(beforeSafeInterrupt, Is.GreaterThan(50));

        string toastMessage = null;
        meditation.OnMeditationInterrupted += () => toastMessage = meditation.LastInterruptionMessage;
        meditation.Interrupt(MeditationInterruptionReason.Damage);
        Assert.That(meditation.IsMeditating, Is.False);
        Assert.That(meditation.LastInterruption.Applied, Is.False);
        Assert.That(meditation.LastInterruption.Severity, Is.EqualTo(0));
        Assert.That(meditation.LastInterruptionMessage, Does.Contain("безопасная зона Алтаря"));
        Assert.That(toastMessage, Does.Contain("без штрафа"));
        Assert.That(CultivationVfxBridge.ShouldPlayQiSurge(meditation), Is.False,
            "Мягкий выход в безопасной зоне не проигрывает всплеск QiSurge (R7-07).");
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(beforeSafeInterrupt));
        Assert.That(debuffs.Active.Count, Is.EqualTo(0));

        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        meditation.RequestManualStop();
        Assert.That(meditation.IsMeditating, Is.False);
        Assert.That(meditation.LastInterruption.Applied, Is.False);
        Assert.That(meditation.LastInterruptionMessage, Does.Contain("безопасная зона Алтаря"));
        Assert.That(CultivationVfxBridge.ShouldPlayQiSurge(meditation), Is.False,
            "Безопасная ручная остановка также не проигрывает QiSurge (R7-07).");
        Assert.That(debuffs.Active.Count, Is.EqualTo(0));

        // Вне зоны прежние последствия сохраняются: стадия «Срыв Ци», дебаф, потеря опыта.
        meditation.UnregisterZone(zone);
        Assert.That(meditation.IsInSafeZone, Is.False);
        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        meditation.ApplyTickForTests();
        int beforeUnsafe = cultivation.ExperienceQi;
        Assert.That(beforeUnsafe, Is.GreaterThan(0));
        meditation.Interrupt(MeditationInterruptionReason.Damage);
        Assert.That(meditation.IsMeditating, Is.False);
        Assert.That(meditation.LastInterruption.Applied, Is.True);
        Assert.That(meditation.LastInterruption.Severity, Is.EqualTo(1));
        Assert.That(meditation.LastInterruptionMessage, Does.Contain("Срыв Ци"));
        Assert.That(CultivationVfxBridge.ShouldPlayQiSurge(meditation), Is.True,
            "Вне безопасной зоны прерывание сопровождается всплеском QiSurge.");
        Assert.That(debuffs.Active.Count, Is.GreaterThan(0));
        Assert.That(debuffs.IsMeditationBlocked, Is.True);
        Assert.That(cultivation.ExperienceQi, Is.LessThan(beforeUnsafe));
    }

    [Test]
    public void MeditationStageAdvance_EndsMeditationSoftly_WithoutPenaltyOrQiSurge()
    {
        CultivationConfig config = CultivationConfig.Load();
        MeditationRiskConfig risk = config.MeditationRisk;
        Assert.That(risk, Is.Not.Null);

        var host = Track(new GameObject("MeditationStageAdvanceProbe"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);

        QiComponent qi = host.AddComponent<QiComponent>();
        qi.Configure(100f, 1f, true);
        DaoSystem dao = host.AddComponent<DaoSystem>();
        var path = Track(ScriptableObject.CreateInstance<DaoPath>());
        path.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>());
        dao.Initialize(new List<DaoPath> { path }, cultivation, true,
            new List<DaoType> { DaoType.Sword, DaoType.Fist }, 10, 1);

        CultivationDebuffController debuffs = host.AddComponent<CultivationDebuffController>();
        debuffs.Initialize(risk, cultivation, qi);
        MeditationConsequenceService consequences = host.AddComponent<MeditationConsequenceService>();
        consequences.Initialize(risk, debuffs, cultivation);

        MeditationController meditation = host.AddComponent<MeditationController>();
        meditation.Initialize(cultivation, dao, qi, 1f, 15, 2, 6f, 3f);
        meditation.InitializeRisk(risk, debuffs, consequences, null);

        // Медитация вне безопасной зоны: заполняем ступень и переходим на следующую.
        Assert.That(meditation.EnterMeditation(out string reason), Is.True, reason);
        for (int i = 0; i < 8; i++) meditation.ApplyTickForTests();
        Assert.That(cultivation.ExperienceQi, Is.EqualTo(100));
        Assert.That(cultivation.CanAttemptBreakthrough(out string block), Is.True, block);

        int stageBefore = cultivation.CurrentStage;
        BreakthroughResult result = cultivation.TryBreakthrough(0f);
        Assert.That(result, Is.EqualTo(BreakthroughResult.Success));
        Assert.That(cultivation.CurrentStage, Is.EqualTo(stageBefore + 1), "Ступень повысилась.");

        Assert.That(meditation.IsMeditating, Is.False,
            "Переход на следующую ступень мягко завершает медитацию.");
        Assert.That(meditation.LastInterruption, Is.Not.Null);
        Assert.That(meditation.LastInterruption.Applied, Is.False,
            "При переходе ступени штраф за срыв медитации не применяется.");
        Assert.That(meditation.LastInterruption.Severity, Is.EqualTo(0));
        Assert.That(meditation.LastInterruption.LostExperience, Is.EqualTo(0));
        Assert.That(meditation.LastInterruptionMessage, Does.Contain("без штрафа"));
        Assert.That(CultivationVfxBridge.ShouldPlayQiSurge(meditation), Is.False,
            "Безопасное завершение по переходу ступени не проигрывает QiSurge.");
        Assert.That(debuffs.Active.Count, Is.EqualTo(0), "Дебаф «Срыв Ци» не накладывается.");
        Assert.That(debuffs.IsMeditationBlocked, Is.False);
        Assert.That(meditation.Session.IsActive, Is.False);
    }

    [Test]
    public void Omen_QuietDao_Multiplier_GivesTwentyPercentMoreDaoPoints_OverTime()
    {
        CultivationConfig config = CultivationConfig.Load();
        MeditationRiskConfig risk = config.MeditationRisk;

        var host = Track(new GameObject("MeditationQuietDaoProbe"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        cultivation.Initialize(new List<CultivationRealm> { realm }, 0, 1, 100, 1.45f, 0.35f);

        QiComponent qi = host.AddComponent<QiComponent>();
        qi.Configure(1000f, 1f, true);

        DaoSystem dao = host.AddComponent<DaoSystem>();
        var swordPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        swordPath.Setup(DaoType.Sword, "Путь Меча", string.Empty, string.Empty, Color.white, 200, null,
            new List<TechniqueData>());
        dao.Initialize(new List<DaoPath> { swordPath }, cultivation, true,
            new List<DaoType> { DaoType.Sword }, 10, 1);

        CultivationDebuffController debuffs = host.AddComponent<CultivationDebuffController>();
        debuffs.Initialize(risk, cultivation, qi);
        MeditationConsequenceService consequences = host.AddComponent<MeditationConsequenceService>();
        consequences.Initialize(risk, debuffs, cultivation);

        MeditationController meditation = host.AddComponent<MeditationController>();
        meditation.Initialize(cultivation, dao, qi, 1f, 15, 2, 6f, 3f);
        meditation.InitializeRisk(risk, debuffs, consequences, null);

        int Points() => dao.GetPoints(DaoType.Sword);
        void RunTicks(int count)
        {
            for (int i = 0; i < count; i++) meditation.ApplyTickForTests();
        }

        // Без омена — ровно 2 очка Дао за тик (5 тиков = 10, 60 тиков = 120).
        Assert.That(meditation.EnterMeditation(out string reason), Is.True, reason);
        int start = Points();
        RunTicks(1);
        Assert.That(Points() - start, Is.EqualTo(2), "Без бонуса тик даёт ровно 2 очка Дао.");
        RunTicks(4);
        Assert.That(Points() - start, Is.EqualTo(10), "5 тиков без омена: +10 очков Дао.");
        Assert.That(meditation.Session.AccumulatedDaoPoints, Is.EqualTo(10));
        RunTicks(55);
        Assert.That(Points() - start, Is.EqualTo(120), "60 тиков без омена: +120 очков Дао.");
        meditation.ExitMeditation();

        // Омен «Час Тихого Дао» (×1.2): 5 тиков = 12, 60 тиков = 144 (а не 10/120).
        meditation.ExternalDaoMultiplier = 1.2f;
        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        start = Points();
        RunTicks(5);
        Assert.That(Points() - start, Is.EqualTo(12), "×1.2 за 5 тиков: +12 очков Дао.");
        Assert.That(meditation.Session.AccumulatedDaoPoints, Is.EqualTo(12));
        RunTicks(55);
        Assert.That(Points() - start, Is.EqualTo(144), "×1.2 за 60 тиков: +144 очка Дао.");
        meditation.ExitMeditation();

        // Дробный остаток не переносится в следующую сессию.
        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        start = Points();
        RunTicks(1);
        int firstTickWithOmen = Points() - start;
        Assert.That(firstTickWithOmen, Is.EqualTo(2), "Первый тик ×1.2 даёт 2 очка, дробный остаток копится внутри сессии.");
        meditation.ExitMeditation();
        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        start = Points();
        RunTicks(1);
        Assert.That(Points() - start, Is.EqualTo(2),
            "Остаток 0.4 от прошлой сессии сброшен и не даёт лишнее очко в новой.");
        meditation.ExitMeditation();

        // Зона Алтаря ×2: 5 тиков = 20 без омена и 24 с оменом ×1.2.
        var zoneHost = Track(new GameObject("MeditationQuietDaoZone", typeof(SphereCollider)));
        MeditationZone zone = zoneHost.AddComponent<MeditationZone>();
        zone.SetMultiplier(2f);
        meditation.RegisterZone(zone);
        meditation.ExternalDaoMultiplier = 1f;
        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        start = Points();
        RunTicks(5);
        Assert.That(Points() - start, Is.EqualTo(20), "Алтарь ×2 за 5 тиков: +20 очков Дао.");
        meditation.ExitMeditation();

        meditation.ExternalDaoMultiplier = 1.2f;
        Assert.That(meditation.EnterMeditation(out reason), Is.True, reason);
        start = Points();
        RunTicks(5);
        Assert.That(Points() - start, Is.EqualTo(24), "Алтарь ×2 и омен ×1.2 за 5 тиков: +24 очка Дао.");
        Assert.That(meditation.DaoPointsPerSecond, Is.EqualTo(4.8f).Within(0.001f),
            "Оверлей показывает 2 × 2 × 1.2 = 4.8 очка Дао/с и совпадает с фактом.");
        meditation.ExitMeditation();
        meditation.UnregisterZone(zone);
    }

    [Test]
    public void AltarMeditationSafeZone_CoversSpawn_AndRegistersStayInsideZone()
    {
        var altarGo = Track(new GameObject("AltarSafeZoneProbe", typeof(BoxCollider)));
        altarGo.transform.position = new Vector3(3.3f, 36.9f, -1.3f);
        Altar altar = altarGo.AddComponent<Altar>();

        MethodInfo awake = typeof(Altar).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(awake, Is.Not.Null);
        awake.Invoke(altar, null);

        MeditationZone zone = altarGo.GetComponentInChildren<MeditationZone>(true);
        Assert.That(zone, Is.Not.Null, "Алтарь создаёт зону медитации.");
        Assert.That(zone.transform, Is.Not.EqualTo(altarGo.transform),
            "Зона медитации вынесена в отдельный дочерний объект и не раздувает триггер E.");

        SphereCollider sphere = zone.GetComponent<SphereCollider>();
        Assert.That(sphere, Is.Not.Null, "Безопасная зона медитации — сферический триггер вокруг алтаря.");
        Assert.That(sphere.isTrigger, Is.True);

        Vector3 spawn = new Vector3(0f, 37f, 0f);
        Vector3 zoneCenter = sphere.transform.TransformPoint(sphere.center);
        Assert.That(Vector3.Distance(spawn, zoneCenter), Is.LessThanOrEqualTo(sphere.radius),
            "Безопасная зона Алтаря покрывает стартовую площадку (радиус " + sphere.radius + ").");

        var playerGo = Track(new GameObject("AltarSafeZonePlayerProbe", typeof(CapsuleCollider)));
        playerGo.transform.position = spawn;
        MeditationController controller = playerGo.AddComponent<MeditationController>();
        MethodInfo stay = typeof(MeditationZone).GetMethod("OnTriggerStay", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(stay, Is.Not.Null);
        stay.Invoke(zone, new object[] { playerGo.GetComponent<Collider>() });
        Assert.That(controller.IsInSafeZone, Is.True,
            "OnTriggerStay регистрирует игрока, появившегося внутри зоны до создания MeditationController.");
    }

    [Test]
    public void SkillListLayout_ReservesRightColumn_AndMeditationOverlayHasVerticalGaps()
    {
        var listHost = new GameObject("SkillListLayoutProbe");
        try
        {
            SkillListUI list = listHost.AddComponent<SkillListUI>();
            FieldInfo rowHeightField = typeof(SkillListUI).GetField("rowHeight",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.That(rowHeightField, Is.Not.Null);
            float rowHeight = (float)rowHeightField.GetValue(list);
            Assert.That(rowHeight, Is.InRange(112f, 124f), "Высота строки техники не даёт тексту наезжать на кнопки.");

            float wideWidth = SkillListUI.ComputeDescriptionWidth(1160f);
            float guestWidth = SkillListUI.ComputeDescriptionWidth(960f);
            Assert.That(wideWidth, Is.GreaterThan(600f));
            Assert.That(guestWidth, Is.GreaterThan(400f));
            Assert.That(SkillListUI.LeftColumnX + wideWidth + SkillListUI.DescriptionRightInset,
                Is.LessThanOrEqualTo(1160.01f), "Левая колонка описания не заходит в правую колонку.");
            Assert.That(SkillListUI.RightColumnMargin + SkillListUI.RightColumnWidth,
                Is.LessThanOrEqualTo(SkillListUI.DescriptionRightInset),
                "Правая колонка статуса/кнопок отделена от описания зазором.");
        }
        finally
        {
            Object.DestroyImmediate(listHost);
        }

        var overlayHost = new GameObject("MeditationOverlayLayoutProbe", typeof(RectTransform));
        try
        {
            MeditationUI overlay = overlayHost.AddComponent<MeditationUI>();
            overlay.Build(null, null, null);
            string[] order =
            {
                "Experience", "XpBar", "Dao", "DaoBar", "Comprehension",
                "Rates", "Session", "PointsHint", "NextStep"
            };
            RectTransform[] rects = new RectTransform[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                Transform found = overlay.transform.Find(order[i]);
                Assert.That(found, Is.Not.Null, "Нет элемента оверлея медитации: " + order[i]);
                rects[i] = (RectTransform)found;
            }

            for (int i = 0; i < rects.Length - 1; i++)
            {
                float topOfLower = rects[i + 1].anchoredPosition.y + rects[i + 1].sizeDelta.y * 0.5f;
                float bottomOfUpper = rects[i].anchoredPosition.y - rects[i].sizeDelta.y * 0.5f;
                Assert.That(bottomOfUpper - topOfLower, Is.GreaterThanOrEqualTo(6f),
                    "Строки/шкалы оверлея медитации не должны слипаться: " + order[i] + " → " + order[i + 1]);
            }

            var rateText = rects[5].GetComponent<TMPro.TextMeshProUGUI>();
            Assert.That(rateText, Is.Not.Null);
            Assert.That(rateText.color, Is.Not.EqualTo(CultivationUIFactory.TextMuted),
                "Контраст строк скоростей/сессии повышен (Playtest п. 7).");
        }
        finally
        {
            Object.DestroyImmediate(overlayHost);
        }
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
