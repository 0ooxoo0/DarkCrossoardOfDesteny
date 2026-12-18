using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Проверки сохранения прогресса: атомарная запись инвентаря с резервной копией,
/// стартовый набор новичка и совместимость снимков культивации по версиям.
/// </summary>
public class PersistenceTests
{
    private string tempDir;
    private readonly List<Object> created = new List<Object>();

    [SetUp]
    public void SetUp()
    {
        tempDir = Path.Combine(Path.GetTempPath(), "dcd_persist_" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
    }

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            if (created[i] != null) Object.DestroyImmediate(created[i]);
        }
        created.Clear();

        if (Directory.Exists(tempDir))
            Directory.Delete(tempDir, true);
    }

    private T Track<T>(T value) where T : Object
    {
        created.Add(value);
        return value;
    }

    [Test]
    public void InventorySaveStorage_SaveAndLoad_RoundTripsSlotsEquipmentAndWeapon()
    {
        string path = Path.Combine(tempDir, "inventory_save.json");
        var data = new InventorySaveData
        {
            version = 1,
            equippedWeaponId = "weapon_sword",
            weaponSlotItemId = "sword_item"
        };
        data.slots.Add(new InventorySlotSaveData { itemId = "sword_item", quantity = 1 });
        data.slots.Add(new InventorySlotSaveData { itemId = "res.herb.mortal", quantity = 3 });
        data.equippedItems.Add(new EquippedItemSaveData
        {
            itemId = "sword_item",
            slotType = (int)EquipmentSlotType.Weapon
        });

        Assert.That(InventorySaveStorage.Save(path, data), Is.True);
        Assert.That(File.Exists(path), Is.True);

        InventorySaveData loaded;
        bool fromBackup;
        Assert.That(InventorySaveStorage.Load(path, out loaded, out fromBackup), Is.True);
        Assert.That(fromBackup, Is.False);
        Assert.That(loaded.version, Is.EqualTo(1));
        Assert.That(loaded.slots, Has.Count.EqualTo(2));
        Assert.That(loaded.slots[0].itemId, Is.EqualTo("sword_item"));
        Assert.That(loaded.slots[1].itemId, Is.EqualTo("res.herb.mortal"));
        Assert.That(loaded.slots[1].quantity, Is.EqualTo(3));
        Assert.That(loaded.equippedItems, Has.Count.EqualTo(1));
        Assert.That(loaded.equippedItems[0].itemId, Is.EqualTo("sword_item"));
        Assert.That(loaded.equippedItems[0].slotType, Is.EqualTo((int)EquipmentSlotType.Weapon));
        Assert.That(loaded.equippedWeaponId, Is.EqualTo("weapon_sword"));
        Assert.That(loaded.weaponSlotItemId, Is.EqualTo("sword_item"));
    }

    [Test]
    public void InventorySaveStorage_Load_FallsBackToBackup_WhenMainFileIsCorrupted()
    {
        string path = Path.Combine(tempDir, "inventory_save.json");

        var first = new InventorySaveData { version = 1 };
        first.slots.Add(new InventorySlotSaveData { itemId = "res.herb.mortal", quantity = 2 });
        Assert.That(InventorySaveStorage.Save(path, first), Is.True);

        var second = new InventorySaveData { version = 1 };
        second.slots.Add(new InventorySlotSaveData { itemId = "res.herb.mortal", quantity = 9 });
        Assert.That(InventorySaveStorage.Save(path, second), Is.True);
        Assert.That(File.Exists(path + InventorySaveStorage.BackupSuffix), Is.True);

        File.WriteAllText(path, "{ broken json");

        InventorySaveData loaded;
        bool fromBackup;
        Assert.That(InventorySaveStorage.Load(path, out loaded, out fromBackup), Is.True);
        Assert.That(fromBackup, Is.True, "При битом основном файле должна читаться резервная копия.");
        Assert.That(loaded.slots, Has.Count.EqualTo(1));
        Assert.That(loaded.slots[0].quantity, Is.EqualTo(2));

        // Бэкап не затёрт, основной файл восстановлен, битый отложен.
        Assert.That(File.Exists(path + InventorySaveStorage.BackupSuffix), Is.True);
        Assert.That(File.Exists(path + InventorySaveStorage.CorruptSuffix), Is.True);
        Assert.That(InventorySaveStorage.TryReadData(path, out _), Is.True);
    }

    [Test]
    public void InventorySaveStorage_Load_ReturnsFalse_WhenMainAndBackupAreCorrupted()
    {
        string path = Path.Combine(tempDir, "inventory_save.json");
        File.WriteAllText(path, "{ broken json");
        File.WriteAllText(path + InventorySaveStorage.BackupSuffix, "also broken");

        InventorySaveData loaded;
        bool fromBackup;
        Assert.That(InventorySaveStorage.Load(path, out loaded, out fromBackup), Is.False);
        Assert.That(loaded, Is.Null);
        Assert.That(fromBackup, Is.False);
    }

    [Test]
    public void ItemCatalog_ContainsAllItemDataAssets()
    {
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null, "Каталог предметов обязан лежать в Resources.");
        Assert.That(catalog.Items, Is.Not.Null);

        string[] guids = AssetDatabase.FindAssets("t:ItemData", new[] { "Assets" });
        Assert.That(guids.Length, Is.GreaterThanOrEqualTo(51), "В проекте должно быть не меньше базового набора ItemData-ассетов.");
        Assert.That(catalog.Items.Count, Is.EqualTo(guids.Length),
            "В каталоге должен быть каждый ItemData-ассет проекта без пропусков.");

        var catalogIds = new HashSet<string>();
        for (int i = 0; i < catalog.Items.Count; i++)
        {
            ItemData item = catalog.Items[i];
            Assert.That(item, Is.Not.Null, "В каталоге не должно быть null-ссылок.");
            Assert.That(catalogIds.Add(item.itemId), Is.True, "Дублирующийся itemId в каталоге: " + item.itemId);
        }

        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
            Assert.That(item, Is.Not.Null, "Не удалось загрузить ItemData: " + path);
            Assert.That(catalogIds.Contains(item.itemId), Is.True,
                "В каталоге нет ItemData-ассета: " + path + " (" + item.itemId + ")");
        }

        for (int i = 0; i < InventoryStarterKit.Items.Length; i++)
        {
            InventoryStarterKit.Entry entry = InventoryStarterKit.Items[i];
            Assert.That(catalog.FindById(entry.itemId), Is.Not.Null,
                "В каталоге нет стартового предмета: " + entry.itemId);
        }
    }

    private static int TotalItemCount(Inventory inventory, ItemData item)
    {
        if (inventory == null || item == null) return 0;

        int total = inventory.GetItemCount(item);
        InventorySlot equipped = inventory.GetEquipped(EquipmentSlotType.Weapon);
        if (equipped != null && !equipped.IsEmpty && equipped.itemData == item)
            total += equipped.quantity;
        return total;
    }

    [Test]
    public void StarterKit_GrantsOnce_AndReloadDoesNotDuplicate()
    {
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null);

        string path = Path.Combine(tempDir, "inventory_save.json");

        // Первый запуск: сохранения нет — выдаём набор и сохраняем.
        var host1 = Track(new GameObject("InventoryHost1"));
        Inventory inventory1 = host1.AddComponent<Inventory>();
        var saveHost1 = Track(new GameObject("SaveHost1"));
        InventorySaveSystem save1 = saveHost1.AddComponent<InventorySaveSystem>();
        save1.Configure(inventory1, null, catalog.Items, false, null, null, path);

        Assert.That(save1.LoadInventory(), Is.False, "Первый запуск без файла сохранения.");
        Assert.That(InventoryStarterKit.Apply(inventory1, catalog.Items),
            Is.EqualTo(InventoryStarterKit.Items.Length));
        save1.SaveInventory();
        Assert.That(File.Exists(path), Is.True);

        ItemData sword = catalog.FindById("sword_item");
        ItemData healing = catalog.FindById("pill.healing.normal");
        ItemData qiReturn = catalog.FindById("pill.qi.return.normal");
        ItemData herb = catalog.FindById("res.herb.mortal");

        Assert.That(TotalItemCount(inventory1, sword), Is.EqualTo(1));
        Assert.That(inventory1.GetEquipped(EquipmentSlotType.Weapon).itemData, Is.EqualTo(sword),
            "Стартовый меч обязан быть экипирован в слот Weapon.");
        Assert.That(inventory1.GetItemCount(healing), Is.EqualTo(2));
        Assert.That(inventory1.GetItemCount(qiReturn), Is.EqualTo(2));
        Assert.That(inventory1.GetItemCount(herb), Is.EqualTo(3));

        // Повторная инициализация: сохранение есть — набор не дублируется.
        var host2 = Track(new GameObject("InventoryHost2"));
        Inventory inventory2 = host2.AddComponent<Inventory>();
        var saveHost2 = Track(new GameObject("SaveHost2"));
        InventorySaveSystem save2 = saveHost2.AddComponent<InventorySaveSystem>();
        save2.Configure(inventory2, null, catalog.Items, false, null, null, path);

        Assert.That(save2.LoadInventory(), Is.True, "Сохранение должно загрузиться.");
        // Бутстрап выдаёт набор только при !loaded; здесь loaded == true.
        Assert.That(TotalItemCount(inventory2, sword), Is.EqualTo(1));
        Assert.That(inventory2.GetEquipped(EquipmentSlotType.Weapon).itemData, Is.EqualTo(sword),
            "Экипировка меча должна восстанавливаться из сохранения.");
        Assert.That(inventory2.GetItemCount(healing), Is.EqualTo(2));
        Assert.That(inventory2.GetItemCount(qiReturn), Is.EqualTo(2));
        Assert.That(inventory2.GetItemCount(herb), Is.EqualTo(3));
    }

    [Test]
    public void StarterKit_AutoEquipsSword_AndSwordStarterTechniqueFitsSlot4()
    {
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null);

        ItemData sword = catalog.FindById("sword_item");
        ItemData fists = catalog.FindById("fists_item");
        Assert.That(sword, Is.Not.Null);
        Assert.That(sword.weaponData, Is.Not.Null);
        Assert.That(fists, Is.Not.Null);
        Assert.That(fists.weaponData, Is.Not.Null);

        var host = Track(new GameObject("NewPlayerHost"));
        Inventory inventory = host.AddComponent<Inventory>();
        WeaponManager weaponManager = host.AddComponent<WeaponManager>();
        AbilitySystem abilitySystem = host.AddComponent<AbilitySystem>();
        PlayerWeaponEquipBridge equipBridge = host.AddComponent<PlayerWeaponEquipBridge>();
        CultivationAbilityBridge abilityBridge = host.AddComponent<CultivationAbilityBridge>();

        equipBridge.Initialize(inventory, weaponManager, fists.weaponData);
        Assert.That(weaponManager.CurrentWeapon.type, Is.EqualTo(WeaponType.Fists));

        Assert.That(InventoryStarterKit.Apply(inventory, catalog.Items),
            Is.EqualTo(InventoryStarterKit.Items.Length));
        Assert.That(inventory.GetEquipped(EquipmentSlotType.Weapon).itemData, Is.EqualTo(sword));
        Assert.That(weaponManager.CurrentWeapon, Is.EqualTo(sword.weaponData),
            "Стартовый меч должен попасть в руки через мост экипировки.");
        Assert.That(weaponManager.CurrentWeapon.type, Is.EqualTo(WeaponType.Sword));

        TechniqueData swordTech = AssetDatabase.LoadAssetAtPath<TechniqueData>(
            "Assets/Scripts/Cultivation/Data/Techniques/Technique_sword_1.asset");
        Assert.That(swordTech, Is.Not.Null);

        TechniqueData starter = CultivationAbilityBridge.SelectStarterTechnique(
            new[] { swordTech }, weaponManager.CurrentWeapon.type);
        Assert.That(starter, Is.EqualTo(swordTech),
            "С мечом в руках стартовая техника — sword_1.");

        abilityBridge.Initialize(null, null, abilitySystem);
        Assert.That(abilityBridge.AssignTechnique(starter, 3), Is.True,
            "Стартовая техника должна встать в слот 4.");
        Assert.That(abilityBridge.GetAssignedTechnique(3), Is.EqualTo(swordTech));
    }

    [Test]
    public void LegacySave_WithEquippedWeaponId_RestoresWeaponIntoSlot()
    {
        ItemCatalog catalog = AssetDatabase.LoadAssetAtPath<ItemCatalog>("Assets/Resources/Items/ItemCatalog.asset");
        Assert.That(catalog, Is.Not.Null);

        string path = Path.Combine(tempDir, "inventory_save.json");
        var legacy = new InventorySaveData
        {
            version = 0,
            equippedWeaponId = "sword",
            weaponSlotItemId = string.Empty
        };
        Assert.That(InventorySaveStorage.Save(path, legacy), Is.True);

        var weapons = new List<WeaponData>();
        for (int i = 0; i < catalog.Items.Count; i++)
        {
            ItemData item = catalog.Items[i];
            if (item != null && item.weaponData != null && !weapons.Contains(item.weaponData))
                weapons.Add(item.weaponData);
        }

        var host = Track(new GameObject("LegacyHost"));
        Inventory inventory = host.AddComponent<Inventory>();
        WeaponManager weaponManager = host.AddComponent<WeaponManager>();
        var saveHost = Track(new GameObject("LegacySaveHost"));
        InventorySaveSystem save = saveHost.AddComponent<InventorySaveSystem>();
        save.Configure(inventory, weaponManager, catalog.Items, false, null, weapons, path);

        Assert.That(save.LoadInventory(), Is.True);
        Assert.That(weaponManager.CurrentWeapon, Is.Not.Null);
        Assert.That(weaponManager.CurrentWeapon.weaponId, Is.EqualTo("sword"),
            "Старое поле equippedWeaponId должно восстанавливать оружие в руках.");
        Assert.That(inventory.GetEquipped(EquipmentSlotType.Weapon), Is.Not.Null);
        Assert.That(inventory.GetEquipped(EquipmentSlotType.Weapon).itemData, Is.Not.Null);
        Assert.That(inventory.GetEquipped(EquipmentSlotType.Weapon).itemData.itemId, Is.EqualTo("sword_item"),
            "Слот Weapon синхронизируется, чтобы мост не вернул кулаки.");
    }

    [Test]
    public void CultivationSnapshot_WithVersion_AndLegacyWithoutVersion_AreCompatible()
    {
        var snapshot = new CultivationSnapshot
        {
            hasState = true,
            realmIndex = 1,
            stage = 2,
            experienceQi = 40,
            comprehension = 3,
            qi = 80f,
            activeDaoIndex = 0,
            unlockedMask = 1
        };
        snapshot.learnedTechniqueIds = new[] { "sword_1" };
        snapshot.techniqueSlotIds = new[] { "sword_2", string.Empty };
        snapshot.daoSpentPoints = new[] { 1, 0, 0, 0, 0 };

        string json = JsonUtility.ToJson(snapshot);
        CultivationSnapshot parsed;
        Assert.That(CultivationStateCache.TryParseSnapshot(json, out parsed), Is.True);
        Assert.That(parsed.version, Is.EqualTo(CultivationSnapshot.CurrentVersion));
        Assert.That(parsed.realmIndex, Is.EqualTo(1));
        Assert.That(parsed.experienceQi, Is.EqualTo(40));
        Assert.That(parsed.techniqueSlotIds, Is.EqualTo(new[] { "sword_2", string.Empty }));
        Assert.That(parsed.daoSpentPoints[0], Is.EqualTo(1));

        const string legacyJson = "{\"hasState\":true,\"realmIndex\":1,\"stage\":2,\"experienceQi\":40," +
                                  "\"comprehension\":3,\"qi\":80.0,\"activeDaoIndex\":0,\"unlockedMask\":1," +
                                  "\"daoLevels\":[2,0,0,0,0],\"daoPoints\":[20,0,0,0,0]," +
                                  "\"learnedTechniqueIds\":[\"sword_1\"],\"playerHealth\":90,\"playerMaxHealth\":100}";

        Assert.That(CultivationStateCache.TryParseSnapshot(legacyJson, out parsed), Is.True,
            "Старый JSON без поля version обязан читаться.");
        Assert.That(parsed.version, Is.EqualTo(CultivationSnapshot.CurrentVersion),
            "Старый снимок получает актуальную версию после миграции.");
        Assert.That(parsed.experienceQi, Is.EqualTo(40));
        Assert.That(parsed.techniqueSlotIds, Is.Not.Null.And.Length.EqualTo(2));
        Assert.That(parsed.daoSpentPoints, Is.Not.Null.And.Length.EqualTo(DaoTypeInfo.All.Length));

        Assert.That(CultivationStateCache.TryParseSnapshot("{ not json", out parsed), Is.False);
    }
}
