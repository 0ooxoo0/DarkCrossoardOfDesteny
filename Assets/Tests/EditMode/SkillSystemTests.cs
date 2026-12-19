using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Скиллы: доступность техник, активация пассивов по прогрессу, назначение в слоты
/// и миграция сохранения v2 → v3. Проверяет только данные и сервисы, без сцены.
/// </summary>
public class SkillSystemTests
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

    private TechniqueData MakeTechnique(string id, DaoType dao, TechniqueKind kind, int requiredDaoLevel,
        int requiredRealmIndex, float passiveValue = 0f,
        PassiveEffectKind effect = PassiveEffectKind.MaxHealthPercent)
    {
        var technique = Track(ScriptableObject.CreateInstance<TechniqueData>());
        technique.Setup(id, id, string.Empty, string.Empty, dao, kind, 1, requiredDaoLevel, requiredRealmIndex,
            10, 5f, 20, null, null, null);
        technique.SetPassive(effect, passiveValue);
        return technique;
    }

    private DaoSystem MakeDao(params TechniqueData[] techniques)
    {
        var host = Track(new GameObject("DaoHost"));
        var dao = host.AddComponent<DaoSystem>();

        var path = Track(ScriptableObject.CreateInstance<DaoPath>());
        path.Setup(DaoType.Sword, "Меч", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>(techniques));

        var other = Track(ScriptableObject.CreateInstance<DaoPath>());
        other.Setup(DaoType.Fire, "Огонь", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>());

        var cultivationHost = Track(new GameObject("CultivationHost"));
        var cultivation = cultivationHost.AddComponent<CultivationSystem>();
        cultivation.Initialize(new List<CultivationRealm> { MakeRealm() }, 0, 1, 100, 1.45f, 0.35f);

        dao.Initialize(new List<DaoPath> { path, other }, cultivation, true,
            new List<DaoType> { DaoType.Sword, DaoType.Fire }, 10, 1);
        return dao;
    }

    private CultivationRealm MakeRealm()
    {
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Смертное тело", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f,
            new List<string>());
        return realm;
    }

    [Test]
    public void DaoSystem_TechniqueAvailable_RespectsLevelAndRealm()
    {
        TechniqueData early = MakeTechnique("early", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData late = MakeTechnique("late", DaoType.Sword, TechniqueKind.Active, 3, 1);
        DaoSystem dao = MakeDao(early, late);

        Assert.That(dao.IsTechniqueAvailable(early), Is.True, "Техника 1 уровня доступна сразу.");
        Assert.That(dao.IsTechniqueAvailable(late), Is.False, "Техника 3 уровня требует уровня и реалма.");

        dao.AddPoints(DaoType.Sword, 40);
        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(4), "10 очков = 1 уровень, потолок пути 4.");
        Assert.That(dao.IsTechniqueAvailable(late, 4, 1), Is.True,
            "Требования уровня и реалма выполнены — техника доступна.");
    }

    [Test]
    public void DaoSystem_LearnedTechnique_BypassesRequirements()
    {
        TechniqueData late = MakeTechnique("late", DaoType.Sword, TechniqueKind.Active, 9, 3);
        DaoSystem dao = MakeDao(late);

        Assert.That(dao.IsTechniqueAvailable(late), Is.False, "Без свитка требования не выполнены.");
        Assert.That(dao.AddLearnedTechnique(late), Is.True, "Свиток учит технику.");
        Assert.That(dao.IsTechniqueAvailable(late), Is.True, "Выучка обходит требования.");
    }

    [Test]
    public void DaoSystem_RestoreState_KeepsLearnedTechniques()
    {
        TechniqueData technique = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        DaoSystem dao = MakeDao(technique);
        dao.AddLearnedTechnique(technique);

        dao.RestoreState(new[] { 2, 0 }, new[] { 20, 0 }, 1, 0, new[] { "sword_1" });

        Assert.That(dao.GetLevel(DaoType.Sword), Is.EqualTo(2), "Уровень восстановлен.");
        Assert.That(dao.HasLearnedTechnique("sword_1"), Is.True, "Выученные техники восстановлены.");
        Assert.That(dao.IsDaoUnlocked(DaoType.Sword), Is.True, "Маска открытых Дао восстановлена.");
    }

    [Test]
    public void DaoSystem_RestoreState_EmptyUnlockedMask_MigratesToStarterPathsAndActiveDao()
    {
        DaoSystem dao = MakeDao();
        dao.RestoreState(new[] { 0, 0, 0, 0, 0 }, new[] { 0, 0, 0, 0, 0 }, 0, 0);

        Assert.That(dao.IsDaoUnlocked(DaoType.Sword), Is.True,
            "Старый сейв с unlockedMask=0 мигрирует к стартовым путям.");
        Assert.That(dao.IsDaoUnlocked(DaoType.Fire), Is.True);
        Assert.That(dao.ActiveDao, Is.EqualTo(DaoType.Sword),
            "Активный путь после миграции открыт.");
        dao.AddPoints(DaoType.Sword, 3);
        Assert.That(dao.GetPoints(DaoType.Sword), Is.EqualTo(3),
            "Медитация снова начисляет очки Дао в мигрированном сейве.");
    }

    [Test]
    public void DaoSystem_RestoreState_ActiveIndexLocked_FallsBackToUnlockedPath()
    {
        DaoSystem dao = MakeDao();
        // Маска 2 = открыт только второй путь; activeIndex=0 (Sword) закрыт.
        dao.RestoreState(new[] { 2, 0 }, new[] { 20, 0 }, 2, 0, new string[0]);

        Assert.That(dao.ActiveDao.HasValue, Is.True);
        Assert.That(dao.IsDaoUnlocked(dao.ActiveDao.Value), Is.True,
            "Активным не остаётся закрытый путь.");
    }

    [Test]
    public void PassiveSkillService_ActivatesByProgress_WithoutScroll()
    {
        TechniqueData passive = MakeTechnique("sword_passive", DaoType.Sword, TechniqueKind.Passive, 2, 0,
            0.1f, PassiveEffectKind.MeleeDamagePercent);
        DaoSystem dao = MakeDao(passive);

        var serviceHost = Track(new GameObject("PassiveHost"));
        var service = serviceHost.AddComponent<PassiveSkillService>();
        service.Initialize(dao, dao.Cultivation, null, null, null, null);

        Assert.That(service.IsPassiveActive(passive), Is.False, "Уровень 1 < требуемого 2 — пассив молчит.");
        Assert.That(service.GetInactiveReason(passive), Does.Contain("Нужен Дао 2"));

        dao.AddPoints(DaoType.Sword, 10);
        Assert.That(service.IsPassiveActive(passive), Is.True, "Свиток не нужен: хватает прогресса.");
        Assert.That(service.GetMultiplier(PassiveEffectKind.MeleeDamagePercent), Is.EqualTo(1.1f).Within(0.0001f));
    }

    [Test]
    public void PassiveSkillService_LockedDao_StaysInactive()
    {
        TechniqueData passive = MakeTechnique("fire_passive", DaoType.Fire, TechniqueKind.Passive, 1, 0,
            0.1f, PassiveEffectKind.SpellPowerPercent);
        DaoSystem dao = MakeDao(passive);
        // Маска 2 = открыт только Гром: Огонь остаётся закрытым.
        dao.RestoreState(new[] { 5, 0 }, new[] { 50, 0 }, 2, 0, new string[0]);

        var serviceHost = Track(new GameObject("PassiveHost"));
        var service = serviceHost.AddComponent<PassiveSkillService>();
        service.Initialize(dao, dao.Cultivation, null, null, null, null);

        Assert.That(dao.IsDaoUnlocked(DaoType.Fire), Is.False, "Огонь закрыт.");
        Assert.That(service.IsPassiveActive(passive), Is.False, "Пассив закрытого Дао не активируется.");
        Assert.That(service.GetInactiveReason(passive), Does.Contain("Огня"));
    }

    [Test]
    public void CultivationAbilityBridge_AssignReplaceUnassign_Restore()
    {
        TechniqueData first = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData second = MakeTechnique("sword_2", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData passive = MakeTechnique("sword_passive", DaoType.Sword, TechniqueKind.Passive, 1, 0, 0.1f);
        DaoSystem dao = MakeDao(first, second, passive);

        var host = Track(new GameObject("BridgeHost"));
        var system = host.AddComponent<AbilitySystem>();
        var bridge = host.AddComponent<CultivationAbilityBridge>();
        bridge.Initialize(dao, null, system);
        dao.AddLearnedTechnique(first);
        dao.AddLearnedTechnique(second);

        Assert.That(bridge.AssignTechnique(first, 3), Is.True, "Первая техника идёт в слот 4.");
        Assert.That(bridge.GetAssignedTechnique(3), Is.EqualTo(first));
        Assert.That(bridge.AssignTechnique(first, 3), Is.False, "Повторное назначение в тот же слот — no-op.");
        Assert.That(bridge.AssignTechnique(passive, 4), Is.False, "Пассив в слот не кладётся.");

        Assert.That(bridge.AssignTechnique(second, 4), Is.True, "Вторая техника идёт в слот 5.");
        Assert.That(bridge.AssignTechnique(first, 4), Is.True, "Замена слота по явному запросу.");
        Assert.That(bridge.GetAssignedTechnique(4), Is.EqualTo(first));
        Assert.That(bridge.GetAssignedTechnique(3), Is.Null, "Техника не остаётся в двух слотах.");

        Assert.That(bridge.UnassignTechnique(4), Is.True, "Снятие освобождает слот.");
        Assert.That(bridge.RegisteredCount, Is.EqualTo(0));

        Assert.That(bridge.RestoreAssignments(new[] { "sword_2", "" }), Is.EqualTo(1), "Сохранение вернуло один слот.");
        Assert.That(bridge.GetAssignedTechnique(3), Is.EqualTo(second));
    }

    [Test]
    public void AssignTechnique_RejectsUnlearned_AndAcceptsLearned()
    {
        TechniqueData technique = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        DaoSystem dao = MakeDao(technique);

        var host = Track(new GameObject("BridgeLearnHost"));
        var system = host.AddComponent<AbilitySystem>();
        var bridge = host.AddComponent<CultivationAbilityBridge>();
        bridge.Initialize(dao, null, system);

        Assert.That(bridge.AssignTechnique(technique, 3), Is.False,
            "Неизученную технику назначать нельзя.");
        Assert.That(bridge.LastAssignMessage, Does.Contain("изучите"));
        Assert.That(bridge.GetAssignedTechnique(3), Is.Null);

        dao.AddLearnedTechnique(technique);
        Assert.That(bridge.AssignTechnique(technique, 3), Is.True,
            "Изученная техника назначается в слот 4.");
        Assert.That(bridge.GetAssignedTechnique(3), Is.EqualTo(technique));
    }

    [Test]
    public void StarterTechniqueAssets_AreFree_AndUnlockWithoutDaoPoints()
    {
        TechniqueData sword1 = AssetDatabase.LoadAssetAtPath<TechniqueData>(
            "Assets/Scripts/Cultivation/Data/Techniques/Technique_sword_1.asset");
        TechniqueData fist1 = AssetDatabase.LoadAssetAtPath<TechniqueData>(
            "Assets/Scripts/Cultivation/Data/Techniques/Technique_fist_1.asset");
        Assert.That(sword1, Is.Not.Null);
        Assert.That(fist1, Is.Not.Null);

        Assert.That(sword1.Starter, Is.True, "sword_1 — стартовый узел.");
        Assert.That(sword1.UnlockCost, Is.EqualTo(0), "sword_1 должен быть бесплатным.");
        Assert.That(fist1.Starter, Is.True, "fist_1 — стартовый узел.");
        Assert.That(fist1.UnlockCost, Is.EqualTo(0), "fist_1 должен быть бесплатным.");

        DaoSystem dao = MakeDao(sword1);
        Assert.That(dao.GetFreePoints(DaoType.Sword), Is.EqualTo(0));
        Assert.That(dao.GetUnlockBlockReason(sword1), Is.Empty,
            "Стартовый узел доступен без очков, уровня и реалма.");
        Assert.That(dao.TryUnlockTechnique(sword1), Is.True,
            "Новый игрок изучает sword_1 сразу, до медитации.");

        CultivationConfig config = CultivationConfig.Load();
        Assert.That(config, Is.Not.Null);
        Assert.That(config.StartingDaoPoints, Is.GreaterThanOrEqualTo(5),
            "Новому игроку выдаются стартовые очки Дао.");
        Assert.That(CultivationBootstrap.ShouldGrantStartingDaoPoints(false, 10), Is.True);
        Assert.That(CultivationBootstrap.ShouldGrantStartingDaoPoints(true, 10), Is.False,
            "Существующее сохранение не получает добавку стартовых очков.");
    }

    [Test]
    public void DaoSystem_LockedDao_IsUnavailable_AndAvailableListCoversOpenSchools()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData fist1 = MakeTechnique("fist_1", DaoType.Fist, TechniqueKind.Active, 1, 0);
        TechniqueData fire1 = MakeTechnique("fire_1", DaoType.Fire, TechniqueKind.Active, 1, 0);

        var host = Track(new GameObject("DaoOpenPathsHost"));
        DaoSystem dao = host.AddComponent<DaoSystem>();
        var swordPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        swordPath.Setup(DaoType.Sword, "Меч", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData> { sword1 });
        var fistPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        fistPath.Setup(DaoType.Fist, "Кулак", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData> { fist1 });
        var firePath = Track(ScriptableObject.CreateInstance<DaoPath>());
        firePath.Setup(DaoType.Fire, "Огонь", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData> { fire1 });

        var cultHost = Track(new GameObject("DaoOpenPathsCultivation"));
        CultivationSystem cultivation = cultHost.AddComponent<CultivationSystem>();
        cultivation.Initialize(new List<CultivationRealm> { MakeRealm() }, 0, 1, 100, 1.45f, 0.35f);

        dao.Initialize(new List<DaoPath> { swordPath, fistPath, firePath }, cultivation, true,
            new List<DaoType> { DaoType.Sword, DaoType.Fist }, 10, 1);

        Assert.That(dao.IsTechniqueAvailable(fire1), Is.False,
            "Техника закрытого пути недоступна даже при выполненных требованиях.");
        Assert.That(dao.GetAvailableTechniques().Contains(sword1), Is.True);
        Assert.That(dao.GetAvailableTechniques().Contains(fist1), Is.True,
            "Список доступных техник включает обе стартовые школы, а не только активный Дао.");
        Assert.That(dao.GetAvailableTechniques().Contains(fire1), Is.False);
    }

    [Test]
    public void ValidateCultivation_AllowsOtherUnlockedDao_WithoutActiveDao()
    {
        TechniqueData fistTech = MakeTechnique("fist_1", DaoType.Fist, TechniqueKind.Active, 1, 0);
        // Fist-техника ближнего боя требует кулаки.
        TechniqueData dummy = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);

        var host = Track(new GameObject("DaoActivationHost"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        QiComponent qi = host.AddComponent<QiComponent>();
        DaoSystem dao = host.AddComponent<DaoSystem>();
        WeaponManager weapons = host.AddComponent<WeaponManager>();
        AbilitySystem system = host.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge = host.AddComponent<CultivationAbilityBridge>();

        cultivation.Initialize(new List<CultivationRealm> { MakeRealm() }, 0, 1, 100, 1.45f, 0.35f);
        qi.Configure(100f, 1f, true);

        var swordPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        swordPath.Setup(DaoType.Sword, "Меч", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData> { dummy });
        var fistPath = Track(ScriptableObject.CreateInstance<DaoPath>());
        fistPath.Setup(DaoType.Fist, "Кулак", string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData> { fistTech });
        dao.Initialize(new List<DaoPath> { swordPath, fistPath }, cultivation, true,
            new List<DaoType> { DaoType.Sword, DaoType.Fist }, 10, 1);

        Assert.That(dao.ActiveDao, Is.EqualTo(DaoType.Sword), "Активен стартовый путь Меча.");
        dao.AddLearnedTechnique(fistTech);

        WeaponData fists = Track(ScriptableObject.CreateInstance<WeaponData>());
        fists.weaponId = "test_fists";
        fists.type = WeaponType.Fists;
        fists.abilities = new List<AbilityData>();
        weapons.EquipWeapon(fists);

        bridge.Initialize(dao, qi, system);
        Assert.That(bridge.AssignTechnique(fistTech, 3), Is.True);
        Assert.That(system.CanActivateAbility(3, out string reason), Is.True,
            "Кулак работает без смены активного Дао: " + reason);
    }

    [Test]
    public void CultivationSnapshot_V2Json_ReadsAsV3WithEmptySlots()
    {
        const string legacyJson = "{\"hasState\":true,\"realmIndex\":1,\"stage\":2,\"experienceQi\":40," +
                                  "\"comprehension\":3,\"qi\":80.0,\"activeDaoIndex\":0,\"unlockedMask\":1," +
                                  "\"daoLevels\":[2,0,0,0,0],\"daoPoints\":[20,0,0,0,0]," +
                                  "\"learnedTechniqueIds\":[\"sword_1\"],\"playerHealth\":90,\"playerMaxHealth\":100}";

        var snapshot = JsonUtility.FromJson<CultivationSnapshot>(legacyJson);

        Assert.That(snapshot, Is.Not.Null, "Старый JSON читается без исключения.");
        Assert.That(snapshot.techniqueSlotIds, Is.Not.Null.And.Length.EqualTo(2),
            "Поле слотов есть, но оба слота пустые: миграция без исключений.");
        Assert.That(string.IsNullOrEmpty(snapshot.techniqueSlotIds[0]) &&
                    string.IsNullOrEmpty(snapshot.techniqueSlotIds[1]), Is.True,
            "В v2 назначений не было — слоты пусты.");
        Assert.That(snapshot.experienceQi, Is.EqualTo(40), "Старые поля сохранены.");
    }
}
