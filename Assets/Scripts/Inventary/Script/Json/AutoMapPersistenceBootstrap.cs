using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using DarkCrossroad.World;

/// <summary>
/// Автоподключение сохранения инвентаря в AutoMap без правки сцены:
/// находит игрока, его Inventory и WeaponManager, поднимает ItemCatalog
/// из Resources, загружает сохранение или выдаёт стартовый набор новичку.
/// </summary>
[DefaultExecutionOrder(-80)]
public class AutoMapPersistenceBootstrap : MonoBehaviour
{
    private const string AutoMapSceneName = "AutoMap";
    private const float PlayerWaitSeconds = 5f;

    private static bool booted;

    public static AutoMapPersistenceBootstrap Instance { get; private set; }
    public InventorySaveSystem SaveSystem { get; private set; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void InitializeOnLoad()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        booted = false;
        TryBoot();
    }

    private static void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        booted = false;
        TryBoot();
    }

    private static bool IsAutoMapScene()
    {
        return SceneManager.GetActiveScene().name == AutoMapSceneName || WorldBootstrap.Active != null;
    }

    private static void TryBoot()
    {
        if (booted || !IsAutoMapScene()) return;

        booted = true;
        var go = new GameObject("[AutoMapPersistence]");
        go.AddComponent<AutoMapPersistenceBootstrap>();
    }

    private void Awake()
    {
        Instance = this;
    }

    private IEnumerator Start()
    {
        float deadline = Time.realtimeSinceStartup + PlayerWaitSeconds;
        Inventory inventory = null;

        while (inventory == null && Time.realtimeSinceStartup < deadline)
        {
            inventory = FindFirstObjectByType<Inventory>(FindObjectsInactive.Include);
            if (inventory == null) yield return null;
        }

        if (inventory == null)
        {
            Debug.LogWarning("[Persistence] В AutoMap не найден Inventory — сохранение инвентаря отключено.");
            Destroy(gameObject);
            yield break;
        }

        WeaponManager weaponManager = FindFirstObjectByType<WeaponManager>(FindObjectsInactive.Include);
        WeaponSlotUI weaponSlot = FindFirstObjectByType<WeaponSlotUI>(FindObjectsInactive.Include);

        ItemCatalog catalog = ItemCatalog.Load();
        List<ItemData> items = new List<ItemData>();
        if (catalog != null && catalog.Items != null)
        {
            for (int i = 0; i < catalog.Items.Count; i++)
            {
                if (catalog.Items[i] != null) items.Add(catalog.Items[i]);
            }
        }

        // Без каталога нельзя ни загружать, ни сохранять инвентарь:
        // LoadInventory очистил бы слоты и не нашёл ни одного предмета.
        if (catalog == null || items.Count == 0)
        {
            Debug.LogError("[Persistence] Не найден или пуст Resources/Items/ItemCatalog — " +
                           "сохранение инвентаря отключено, существующие данные не трогаю.");
            Destroy(gameObject);
            yield break;
        }

        List<WeaponData> weapons = CollectWeapons(items);
        if (weaponManager != null && weaponManager.CurrentWeapon != null && !weapons.Contains(weaponManager.CurrentWeapon))
            weapons.Add(weaponManager.CurrentWeapon);

        InventorySaveSystem save = FindFirstObjectByType<InventorySaveSystem>(FindObjectsInactive.Include);
        if (save == null)
        {
            var go = new GameObject("[InventorySaveSystem]");
            save = go.AddComponent<InventorySaveSystem>();
        }

        save.Configure(inventory, weaponManager, items, false, weaponSlot, weapons);
        SaveSystem = save;

        // Мост экипировки оружия подписывается до загрузки, чтобы надетый меч
        // из сохранения сразу оказался в руках (EquipmentSlot.prefab без ссылки).
        PlayerWeaponEquipBridge equipBridge = null;
        WeaponData unarmed = null;
        if (catalog != null)
        {
            ItemData fists = catalog.FindById("fists_item");
            if (fists != null) unarmed = fists.weaponData;
        }
        if (weaponManager != null)
        {
            GameObject bridgeHost = weaponManager.gameObject;
            equipBridge = bridgeHost.GetComponent<PlayerWeaponEquipBridge>();
            if (equipBridge == null) equipBridge = bridgeHost.AddComponent<PlayerWeaponEquipBridge>();
            equipBridge.Initialize(inventory, weaponManager, unarmed);
        }

        bool loaded = save.LoadInventory();
        if (!loaded)
        {
            int granted = InventoryStarterKit.Apply(inventory, items);
            Debug.Log("[Persistence] Новое сохранение: выдан стартовый набор (" + granted + " поз.).");
            save.SaveInventory();
        }

        if (equipBridge != null) equipBridge.SyncFromEquipment();
    }

    private static List<WeaponData> CollectWeapons(IReadOnlyList<ItemData> items)
    {
        var weapons = new List<WeaponData>();
        if (items == null) return weapons;

        for (int i = 0; i < items.Count; i++)
        {
            ItemData item = items[i];
            if (item != null && item.weaponData != null && !weapons.Contains(item.weaponData))
                weapons.Add(item.weaponData);
        }
        return weapons;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }
}
