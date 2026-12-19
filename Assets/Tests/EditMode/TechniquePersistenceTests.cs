using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Проверки слотов техник 4–5, стартовой техники под оружие и моста
/// «экипировка из инвентаря → оружие в руках».
/// </summary>
public class TechniquePersistenceTests
{
    private readonly List<Object> created = new List<Object>();

    [SetUp]
    public void SetUp()
    {
        CultivationStateCache.Reset(false);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }
        created.Clear();
        CultivationStateCache.Reset(false);
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    private TechniqueData MakeTechnique(string id, DaoType dao, TechniqueKind kind, int requiredDaoLevel,
        int requiredRealmIndex, int qiCost = 15, int power = 35)
    {
        var technique = Track(ScriptableObject.CreateInstance<TechniqueData>());
        technique.Setup(id, id, string.Empty, string.Empty, dao, kind, 1, requiredDaoLevel, requiredRealmIndex,
            qiCost, 5f, power, null, null, null);
        return technique;
    }

    private CultivationRealm MakeRealm()
    {
        var realm = Track(ScriptableObject.CreateInstance<CultivationRealm>());
        realm.Setup("Реалм", string.Empty, string.Empty, 0, 3, 0f, 0f, 0f, 0, 0.35f, new List<string>());
        return realm;
    }

    private DaoPath MakeDaoPath(DaoType type, params TechniqueData[] techniques)
    {
        var path = Track(ScriptableObject.CreateInstance<DaoPath>());
        path.Setup(type, type.ToString(), string.Empty, string.Empty, Color.white, 4, null,
            new List<TechniqueData>(techniques));
        return path;
    }

    private DaoSystem MakeDao(out CultivationSystem cultivation, params TechniqueData[] swordTechniques)
    {
        var cultivationHost = Track(new GameObject("CultivationHost"));
        cultivation = cultivationHost.AddComponent<CultivationSystem>();
        cultivation.Initialize(new List<CultivationRealm> { MakeRealm() }, 0, 1, 100, 1.45f, 0.35f);

        var daoHost = Track(new GameObject("DaoHost"));
        DaoSystem dao = daoHost.AddComponent<DaoSystem>();
        var paths = new List<DaoPath>
        {
            MakeDaoPath(DaoType.Sword, swordTechniques),
            MakeDaoPath(DaoType.Fire)
        };
        dao.Initialize(paths, cultivation, true, new List<DaoType> { DaoType.Sword, DaoType.Fire }, 10, 1);
        return dao;
    }

    [Test]
    public void TryRestore_RestoresSavedTechniqueSlots4And5_AfterBridgeInitialized()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData sword2 = MakeTechnique("sword_2", DaoType.Sword, TechniqueKind.Active, 1, 0);

        DaoSystem dao1 = MakeDao(out CultivationSystem cultivation1, sword1, sword2);
        var host1 = Track(new GameObject("AbilityHost1"));
        AbilitySystem system1 = host1.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge1 = host1.AddComponent<CultivationAbilityBridge>();
        bridge1.Initialize(dao1, null, system1);
        dao1.AddLearnedTechnique(sword2);
        dao1.AddLearnedTechnique(sword1);

        Assert.That(bridge1.AssignTechnique(sword2, 3), Is.True, "sword_2 в слот 4.");
        Assert.That(bridge1.AssignTechnique(sword1, 4), Is.True, "sword_1 в слот 5.");
        Assert.That(bridge1.GetAssignedTechnique(3), Is.EqualTo(sword2));
        Assert.That(bridge1.GetAssignedTechnique(4), Is.EqualTo(sword1));

        CultivationStateCache.Capture(cultivation1, dao1, null, null, null, null, bridge1);
        Assert.That(CultivationStateCache.HasState, Is.True);
        Assert.That(CultivationStateCache.HasSavedTechniqueSlots, Is.True);

        // Новая сессия: мост инициализируется до TryRestore, как в CultivationBootstrap.
        TechniqueData sword1b = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData sword2b = MakeTechnique("sword_2", DaoType.Sword, TechniqueKind.Active, 1, 0);
        DaoSystem dao2 = MakeDao(out CultivationSystem cultivation2, sword1b, sword2b);
        var host2 = Track(new GameObject("AbilityHost2"));
        AbilitySystem system2 = host2.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge2 = host2.AddComponent<CultivationAbilityBridge>();
        bridge2.Initialize(dao2, null, system2);

        Assert.That(CultivationStateCache.TryRestore(cultivation2, dao2, null, null, null, null, bridge2),
            Is.True, "Снимок культивации должен восстановиться.");
        Assert.That(bridge2.GetAssignedTechnique(3), Is.Not.Null, "Слот 4 должен восстановиться.");
        Assert.That(bridge2.GetAssignedTechnique(3).TechniqueId, Is.EqualTo("sword_2"));
        Assert.That(bridge2.GetAssignedTechnique(4), Is.Not.Null, "Слот 5 должен восстановиться.");
        Assert.That(bridge2.GetAssignedTechnique(4).TechniqueId, Is.EqualTo("sword_1"));
    }

    [Test]
    public void Capture_WithBridge_FlagsExplicitSlots_AndUnassignAllPersistsWithoutAutoAssign()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData sword2 = MakeTechnique("sword_2", DaoType.Sword, TechniqueKind.Active, 1, 0);
        DaoSystem dao = MakeDao(out CultivationSystem cultivation, sword1, sword2);
        var host = Track(new GameObject("EmptyBridgeHost"));
        AbilitySystem system = host.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge = host.AddComponent<CultivationAbilityBridge>();
        bridge.Initialize(dao, null, system);
        dao.AddLearnedTechnique(sword1);
        dao.AddLearnedTechnique(sword2);

        Assert.That(bridge.RegisteredCount, Is.EqualTo(0));
        CultivationStateCache.Capture(cultivation, dao, null, null, null, null, bridge);
        Assert.That(CultivationStateCache.HasSavedTechniqueSlots, Is.True,
            "При наличии моста слоты сохраняются как явные даже пустыми (C6-16).");
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(0, true,
                CultivationStateCache.HasSavedTechniqueSlots), Is.False,
            "Явные слоты (включая пустые) блокируют автоназначение стартовой техники.");

        // Игрок назначил технику и снял её (все слоты пусты) → Capture → Restore:
        // слоты остаются пустыми, автоназначения нет.
        Assert.That(bridge.AssignTechnique(sword1, 3), Is.True);
        Assert.That(bridge.UnassignTechnique(3), Is.True);
        Assert.That(bridge.GetAssignedTechnique(3), Is.Null);
        CultivationStateCache.Capture(cultivation, dao, null, null, null, null, bridge);
        Assert.That(CultivationStateCache.HasSavedTechniqueSlots, Is.True);

        TechniqueData sword1b = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData sword2b = MakeTechnique("sword_2", DaoType.Sword, TechniqueKind.Active, 1, 0);
        DaoSystem dao2 = MakeDao(out CultivationSystem cultivation2, sword1b, sword2b);
        var host2 = Track(new GameObject("EmptyBridgeHost2"));
        AbilitySystem system2 = host2.AddComponent<AbilitySystem>();
        CultivationAbilityBridge bridge2 = host2.AddComponent<CultivationAbilityBridge>();
        bridge2.Initialize(dao2, null, system2);

        Assert.That(CultivationStateCache.TryRestore(cultivation2, dao2, null, null, null, null, bridge2),
            Is.True);
        Assert.That(bridge2.GetAssignedTechnique(3), Is.Null, "Снятая техника не возвращается.");
        Assert.That(bridge2.GetAssignedTechnique(4), Is.Null);
        Assert.That(bridge2.RegisteredCount, Is.EqualTo(0),
            "После загрузки явно пустых слотов автоназначение не срабатывает.");
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(bridge2.RegisteredCount, true,
            CultivationStateCache.HasSavedTechniqueSlots), Is.False);

        // Старый сейв без поля hasTechniqueSlots (false) мигрирует как раньше.
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(0, true, false), Is.True,
            "Старый сейв без явных слотов получает стартовую технику.");
    }

    [Test]
    public void StarterTechnique_IsNotSelected_WhenWeaponIncompatible()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0);
        TechniqueData fist1 = MakeTechnique("fist_1", DaoType.Fist, TechniqueKind.Active, 1, 0);
        TechniqueData passive = MakeTechnique("sword_passive", DaoType.Sword, TechniqueKind.Passive, 1, 0);

        var onlySword = new[] { sword1, passive };
        Assert.That(CultivationAbilityBridge.SelectStarterTechnique(onlySword, WeaponType.Fists), Is.Null,
            "С кулаками sword_1 не должна становиться стартовой техникой.");
        Assert.That(CultivationAbilityBridge.SelectStarterTechnique(onlySword, WeaponType.Sword), Is.EqualTo(sword1));
        Assert.That(CultivationAbilityBridge.SelectStarterTechnique(new[] { sword1, fist1 }, WeaponType.Fists),
            Is.EqualTo(fist1));
        Assert.That(CultivationAbilityBridge.SelectStarterTechnique(new[] { passive }, WeaponType.Fists), Is.Null,
            "Пассивная техника не назначается в слот.");
    }

    [Test]
    public void ShouldAutoAssignStarter_RespectsSavedSlots()
    {
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(0, false, false), Is.True,
            "Новый игрок без сохранения получает стартовую технику.");
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(1, false, false), Is.False,
            "Если техника уже есть в слоте, автоназначение не нужно.");
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(0, true, true), Is.False,
            "Явные сохранённые слоты (даже пустые) не перезаписываются.");
        Assert.That(CultivationBootstrap.ShouldAutoAssignStarter(0, true, false), Is.True,
            "Старое сохранение без слотов техник получает стартовую технику.");
    }

    [Test]
    public void WeaponEquipBridge_EquipsSwordFromInventory_AndReturnsFists()
    {
        ItemData swordItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Combat/Items/SwordItem.asset");
        ItemData fistsItem = AssetDatabase.LoadAssetAtPath<ItemData>("Assets/Combat/Items/FistsItem.asset");
        Assert.That(swordItem, Is.Not.Null);
        Assert.That(swordItem.weaponData, Is.Not.Null);
        Assert.That(fistsItem, Is.Not.Null);
        Assert.That(fistsItem.weaponData, Is.Not.Null);

        var host = Track(new GameObject("PlayerHost"));
        Inventory inventory = host.AddComponent<Inventory>();
        WeaponManager weaponManager = host.AddComponent<WeaponManager>();
        PlayerWeaponEquipBridge bridge = host.AddComponent<PlayerWeaponEquipBridge>();

        Assert.That(inventory.AddItem(swordItem, 1), Is.True);
        bridge.Initialize(inventory, weaponManager, fistsItem.weaponData);
        Assert.That(weaponManager.CurrentWeapon, Is.EqualTo(fistsItem.weaponData),
            "Без надетого оружия в руках кулаки.");

        Assert.That(inventory.TryEquip(0, EquipmentSlotType.Weapon), Is.True);
        Assert.That(weaponManager.CurrentWeapon, Is.EqualTo(swordItem.weaponData),
            "Экипировка SwordItem обязана вооружить мечом.");
        Assert.That(weaponManager.CurrentWeapon.type, Is.EqualTo(WeaponType.Sword));

        Assert.That(inventory.Unequip(EquipmentSlotType.Weapon), Is.True);
        Assert.That(weaponManager.CurrentWeapon.type, Is.EqualTo(WeaponType.Fists),
            "После снятия меча возвращаются кулаки.");

        // Восстановление экипировки из сохранения тоже вооружает через событие.
        Assert.That(inventory.RestoreEquipped(EquipmentSlotType.Weapon, swordItem), Is.True);
        Assert.That(weaponManager.CurrentWeapon, Is.EqualTo(swordItem.weaponData));
    }

    [Test]
    public void SwordTechnique_AvailableOnlyWhileSwordEquipped()
    {
        TechniqueData sword1 = MakeTechnique("sword_1", DaoType.Sword, TechniqueKind.Active, 1, 0, 15, 35);
        var host = Track(new GameObject("CombatHost"));
        CultivationSystem cultivation = host.AddComponent<CultivationSystem>();
        QiComponent qi = host.AddComponent<QiComponent>();
        DaoSystem dao = host.AddComponent<DaoSystem>();
        AbilitySystem system = host.AddComponent<AbilitySystem>();
        WeaponManager weaponManager = host.AddComponent<WeaponManager>();
        CultivationAbilityBridge bridge = host.AddComponent<CultivationAbilityBridge>();

        cultivation.Initialize(new List<CultivationRealm> { MakeRealm() }, 0, 1, 100, 1.45f, 0.35f);
        qi.Configure(100f, 1f, true);
        dao.Initialize(new List<DaoPath>
            {
                MakeDaoPath(DaoType.Sword, sword1),
                MakeDaoPath(DaoType.Fire)
            },
            cultivation, true, new List<DaoType> { DaoType.Sword, DaoType.Fire }, 10, 1);
        bridge.Initialize(dao, qi, system);
        dao.AddLearnedTechnique(sword1);

        WeaponData fists = Track(ScriptableObject.CreateInstance<WeaponData>());
        fists.weaponId = "test_fists";
        fists.type = WeaponType.Fists;
        fists.abilities = new List<AbilityData>();

        WeaponData sword = Track(ScriptableObject.CreateInstance<WeaponData>());
        sword.weaponId = "test_sword";
        sword.type = WeaponType.Sword;
        sword.abilities = new List<AbilityData>();

        weaponManager.EquipWeapon(fists);
        Assert.That(bridge.AssignTechnique(sword1, 3), Is.True);

        Assert.That(system.CanActivateAbility(3, out string reason), Is.False,
            "С кулаками sword_1 заблокирована по оружию.");
        Assert.That(reason, Is.Not.Empty);

        weaponManager.EquipWeapon(sword);
        Assert.That(system.CanActivateAbility(3, out reason), Is.True,
            "С мечом sword_1 доступна: " + reason);

        weaponManager.EquipWeapon(fists);
        Assert.That(system.CanActivateAbility(3, out reason), Is.False,
            "После снятия меча sword_1 снова блокируется.");
    }
}
