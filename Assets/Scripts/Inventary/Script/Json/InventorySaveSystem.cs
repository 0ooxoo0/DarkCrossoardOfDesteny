using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>Данные сохранения: слоты сетки, экипировка и слот оружия.</summary>
[System.Serializable]
public class InventorySaveData
{
    /// <summary>Версия схемы. 0 — старое сохранение без сетки инвентаря.</summary>
    public int version;

    public List<InventorySlotSaveData> slots = new List<InventorySlotSaveData>();
    public string equippedWeaponId;
    public string weaponSlotItemId;
    public List<EquippedItemSaveData> equippedItems = new List<EquippedItemSaveData>();
}

/// <summary>Один сохранённый слот сетки.</summary>
[System.Serializable]
public class InventorySlotSaveData
{
    public string itemId;
    public int quantity;
}

/// <summary>Один сохранённый предмет экипировки.</summary>
[System.Serializable]
public class EquippedItemSaveData
{
    public string itemId;
    public int slotType;
}

/// <summary>
/// Сохранение инвентаря в JSON. Для восстановления предметов нужен список
/// allItems: по itemId находится сам ассет. Сетка и экипировка сохраняются вместе.
/// Запись атомарная (через <see cref="InventorySaveStorage"/>), с резервной копией .bak.
/// </summary>
public class InventorySaveSystem : MonoBehaviour
{
    [SerializeField] private Inventory inventory;

    [Header("Weapon")]
    [SerializeField] private WeaponSlotUI weaponSlot;
    [SerializeField] private WeaponManager weaponManager;
    [SerializeField] private List<WeaponData> allWeapons = new List<WeaponData>();
    [SerializeField] private bool loadOnStart;

    [Header("Item Database")]
    [Tooltip("Все ItemData, которые могут встретиться в сохранении.")]
    [SerializeField] private List<ItemData> allItems = new List<ItemData>();

    private string savePath;

    private bool ready;
    private bool loading;
    private bool dirty;
    private float nextSaveTime;

    /// <summary>Актуальная версия схемы сохранения.</summary>
    private const int CurrentVersion = 1;

    /// <summary>Минимальный интервал между автосохранениями по изменениям инвентаря.</summary>
    private const float SaveDebounceSeconds = 2f;

    /// <summary>Путь к файлу сохранения (только чтение).</summary>
    public string SavePath
    {
        get
        {
            EnsureSavePath();
            return savePath;
        }
    }

    /// <summary>Есть ли несохранённые изменения инвентаря.</summary>
    public bool HasPendingChanges => dirty;

    private void Awake()
    {
        EnsureSavePath();
        BindInventory();
    }

    private void Start()
    {
        if (loadOnStart)
            LoadInventory();
        else
            ready = true;
    }

    private void OnDestroy()
    {
        UnbindInventory();
    }

    /// <summary>
    /// Рантайм-настройка (AutoMap-бутстрап, тесты). Заполняет базу предметов
    /// и подписывается на изменения инвентаря.
    /// </summary>
    public void Configure(Inventory targetInventory, WeaponManager targetWeaponManager,
        IEnumerable<ItemData> items, bool loadOnStart,
        WeaponSlotUI targetWeaponSlot = null, IEnumerable<WeaponData> weapons = null,
        string savePathOverride = null)
    {
        loading = true;
        try
        {
            UnbindInventory();
            inventory = targetInventory;
            weaponManager = targetWeaponManager;
            weaponSlot = targetWeaponSlot;
            this.loadOnStart = loadOnStart;

            if (!string.IsNullOrWhiteSpace(savePathOverride))
                savePath = savePathOverride;
            else
                EnsureSavePath();

            allItems = new List<ItemData>();
            if (items != null)
            {
                foreach (ItemData item in items)
                {
                    if (item != null && !allItems.Contains(item)) allItems.Add(item);
                }
            }

            allWeapons = new List<WeaponData>();
            if (weapons != null)
            {
                foreach (WeaponData weapon in weapons)
                {
                    if (weapon != null && !allWeapons.Contains(weapon)) allWeapons.Add(weapon);
                }
            }

            dirty = false;
            ready = false;
            BindInventory();
        }
        finally
        {
            loading = false;
        }
    }

    private void BindInventory()
    {
        if (inventory != null)
        {
            inventory.OnInventoryChanged -= HandleInventoryChanged;
            inventory.OnInventoryChanged += HandleInventoryChanged;
        }
    }

    private void UnbindInventory()
    {
        if (inventory != null)
            inventory.OnInventoryChanged -= HandleInventoryChanged;
    }

    private void HandleInventoryChanged(Inventory changed)
    {
        if (loading) return;
        dirty = true;
    }

    private void Update()
    {
        if (!dirty || loading) return;
        if (Time.unscaledTime < nextSaveTime) return;

        SaveNow();
    }

    private void SaveNow()
    {
        dirty = false;
        nextSaveTime = Time.unscaledTime + SaveDebounceSeconds;
        SaveInventory();
    }

    /// <summary>Собирает слоты, экипировку и оружие в JSON и атомарно пишет файл.</summary>
    public void SaveInventory()
    {
        if (!ready) return;
        EnsureSavePath();
        if (inventory == null && weaponManager == null && weaponSlot == null) return;

        InventorySaveData saveData = ReadExistingSave() ?? new InventorySaveData();
        saveData.version = CurrentVersion;
        if (saveData.slots == null) saveData.slots = new List<InventorySlotSaveData>();
        if (saveData.equippedItems == null) saveData.equippedItems = new List<EquippedItemSaveData>();

        if (inventory != null)
        {
            saveData.slots.Clear();

            for (int i = 0; i < inventory.GetSlotCount(); i++)
            {
                InventorySlot slot = inventory.GetSlot(i);
                InventorySlotSaveData slotSaveData = new InventorySlotSaveData();

                if (slot != null && !slot.IsEmpty)
                {
                    slotSaveData.itemId = slot.itemData.itemId;
                    slotSaveData.quantity = slot.quantity;
                }
                else
                {
                    slotSaveData.itemId = string.Empty;
                    slotSaveData.quantity = 0;
                }

                saveData.slots.Add(slotSaveData);
            }

            saveData.equippedItems.Clear();

            foreach (KeyValuePair<EquipmentSlotType, InventorySlot> pair in inventory.Equipped)
            {
                if (pair.Value == null || pair.Value.IsEmpty) continue;

                saveData.equippedItems.Add(new EquippedItemSaveData
                {
                    itemId = pair.Value.itemData.itemId,
                    slotType = (int)pair.Key
                });
            }
        }

        if (weaponManager != null && weaponManager.CurrentWeapon != null)
            saveData.equippedWeaponId = weaponManager.CurrentWeapon.weaponId;
        else if (weaponSlot != null && weaponSlot.OwnedWeapon != null)
            saveData.equippedWeaponId = weaponSlot.OwnedWeapon.weaponId;

        if (weaponSlot != null && !weaponSlot.IsDisplayOnly && weaponSlot.OwnedItem != null)
            saveData.weaponSlotItemId = weaponSlot.OwnedItem.itemId;

        if (InventorySaveStorage.Save(savePath, saveData))
            dirty = false;
    }

    /// <summary>
    /// Загружает сохранение: сетка, экипировка, оружие.
    /// Возвращает true, если сохранение найдено и применено (в т.ч. из .bak).
    /// </summary>
    public bool LoadInventory()
    {
        EnsureSavePath();
        bool loadedFromBackup;
        InventorySaveData saveData;
        bool loaded = InventorySaveStorage.Load(savePath, out saveData, out loadedFromBackup);

        if (!loaded || saveData == null)
        {
            Debug.Log("[InventorySave] Сохранение не найдено — используется стартовое состояние.");
            ready = true;
            dirty = false;
            return false;
        }

        if (saveData.slots == null) saveData.slots = new List<InventorySlotSaveData>();
        if (saveData.equippedItems == null) saveData.equippedItems = new List<EquippedItemSaveData>();

        loading = true;
        try
        {
            if (inventory != null)
            {
                // Старые сохранения (version 0) писались без сетки инвентаря.
                // Их не применяем, иначе стартовые предметы будут стёрты пустым списком.
                if (saveData.version >= CurrentVersion)
                {
                    inventory.ClearAllSlots();

                    for (int i = 0; i < saveData.slots.Count && i < inventory.GetSlotCount(); i++)
                    {
                        InventorySlotSaveData slotData = saveData.slots[i];
                        if (slotData == null || string.IsNullOrEmpty(slotData.itemId)) continue;

                        ItemData itemData = FindItemById(slotData.itemId);
                        if (itemData != null)
                        {
                            inventory.AddItem(itemData, slotData.quantity);
                        }
                        else
                        {
                            Debug.LogWarning($"Item with ID {slotData.itemId} not found!");
                        }
                    }
                }
            }

            if (saveData.version >= CurrentVersion) RestoreEquippedItems(saveData);
            RestoreWeapon(saveData);
        }
        finally
        {
            loading = false;
            dirty = false;
            ready = true;
        }

        Debug.Log(loadedFromBackup ? "Inventory loaded from backup!" : "Inventory loaded successfully!");
        return true;
    }

    /// <summary>Возвращает экипировку из сохранения и сразу надевает оружие в руки.</summary>
    private void RestoreEquippedItems(InventorySaveData saveData)
    {
        if (inventory == null || saveData == null || saveData.equippedItems == null) return;

        for (int i = 0; i < saveData.equippedItems.Count; i++)
        {
            EquippedItemSaveData entry = saveData.equippedItems[i];
            if (entry == null) continue;

            ItemData item = FindItemById(entry.itemId);
            if (item == null) continue;

            EquipmentSlotType slotType = (EquipmentSlotType)entry.slotType;
            inventory.RestoreEquipped(slotType, item);

            if (slotType == EquipmentSlotType.Weapon && weaponManager != null && item.weaponData != null)
                weaponManager.EquipWeapon(item.weaponData);
        }
    }

    /// <summary>Восстанавливает слот оружия и надетое оружие по старым полям сохранения.</summary>
    private void RestoreWeapon(InventorySaveData saveData)
    {
        if (weaponSlot != null && !weaponSlot.IsDisplayOnly)
        {
            ItemData slotItem = FindItemById(saveData.weaponSlotItemId);
            weaponSlot.RestoreOwnedItem(slotItem);
        }

        WeaponData weapon = FindWeaponById(saveData.equippedWeaponId);
        if (weapon == null && weaponSlot != null)
            weapon = weaponSlot.OwnedWeapon;

        if (weapon != null && weaponManager != null)
        {
            weaponManager.EquipWeapon(weapon);

            // Старый формат (без equippedItems): синхронизируем слот Weapon,
            // чтобы мост экипировки не вернул кулаки поверх восстановленного оружия.
            if (weapon.type != WeaponType.Fists && inventory != null && IsWeaponSlotEmpty())
            {
                ItemData weaponItem = FindItemByWeapon(weapon);
                if (weaponItem != null)
                    inventory.RestoreEquipped(EquipmentSlotType.Weapon, weaponItem);
            }
        }
    }

    private bool IsWeaponSlotEmpty()
    {
        if (inventory == null) return false;
        InventorySlot equipped = inventory.GetEquipped(EquipmentSlotType.Weapon);
        return equipped == null || equipped.IsEmpty;
    }

    private ItemData FindItemByWeapon(WeaponData weapon)
    {
        if (weapon == null || allItems == null) return null;

        for (int i = 0; i < allItems.Count; i++)
        {
            ItemData item = allItems[i];
            if (item == null || item.weaponData != weapon) continue;
            if (item.type == ItemType.Weapon) return item;
        }
        return null;
    }

    private WeaponData FindWeaponById(string weaponId)
    {
        if (string.IsNullOrEmpty(weaponId) || allWeapons == null) return null;

        for (int i = 0; i < allWeapons.Count; i++)
        {
            WeaponData weapon = allWeapons[i];
            if (weapon != null && weapon.weaponId == weaponId) return weapon;
        }
        return null;
    }

    private ItemData FindItemById(string itemId)
    {
        return InventoryStarterKit.FindItem(allItems, itemId);
    }

    private InventorySaveData ReadExistingSave()
    {
        InventorySaveData data;
        return InventorySaveStorage.TryReadData(savePath, out data) ? data : null;
    }

    private void EnsureSavePath()
    {
        if (string.IsNullOrEmpty(savePath))
            savePath = Path.Combine(Application.persistentDataPath, "inventory_save.json");
    }

    // Принудительное сохранение при выходе, сворачивании и потере фокуса.
    private void OnApplicationQuit() => SaveInventory();
    private void OnApplicationPause(bool pauseStatus) { if (pauseStatus) SaveInventory(); }
    private void OnApplicationFocus(bool hasFocus) { if (!hasFocus) SaveInventory(); }

    /// <summary>Удаляет файл сохранения и его резервные копии.</summary>
    public void DeleteSave()
    {
        EnsureSavePath();
        DeleteIfExists(savePath);
        DeleteIfExists(savePath + InventorySaveStorage.BackupSuffix);
        DeleteIfExists(savePath + InventorySaveStorage.CorruptSuffix);
        dirty = false;
        Debug.Log("Save file deleted");
    }

    private static void DeleteIfExists(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception exception) { Debug.LogWarning("[InventorySave] Не удалось удалить файл: " + exception.Message); }
    }

    /// <summary>Есть ли файл сохранения (основной или резервная копия).</summary>
    public bool SaveExists()
    {
        EnsureSavePath();
        return File.Exists(savePath) || File.Exists(savePath + InventorySaveStorage.BackupSuffix);
    }
}
