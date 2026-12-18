using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Стартовый набор нового игрока в AutoMap: позволяет дойти до первого прорыва
/// и попробовать алхимию. Выдаётся только при отсутствии сохранения инвентаря.
/// </summary>
public static class InventoryStarterKit
{
    public struct Entry
    {
        public readonly string itemId;
        public readonly int quantity;

        public Entry(string itemId, int quantity)
        {
            this.itemId = itemId;
            this.quantity = quantity;
        }
    }

    public static readonly Entry[] Items =
    {
        new Entry("sword_item", 1),
        new Entry("pill.healing.normal", 2),
        new Entry("pill.qi.return.normal", 2),
        new Entry("res.herb.mortal", 3)
    };

    /// <summary>Находит предмет по itemId в каталоге. Возвращает null, если не найден.</summary>
    public static ItemData FindItem(IReadOnlyList<ItemData> allItems, string itemId)
    {
        if (allItems == null || string.IsNullOrEmpty(itemId)) return null;

        for (int i = 0; i < allItems.Count; i++)
        {
            ItemData item = allItems[i];
            if (item != null && item.itemId == itemId) return item;
        }
        return null;
    }

    public const string StarterWeaponItemId = "sword_item";

    /// <summary>
    /// Выдаёт стартовый набор в инвентарь и сразу экипирует стартовый меч
    /// (чтобы новый игрок начинал с мечом и совместимой техникой sword_1).
    /// Возвращает количество выданных позиций.
    /// </summary>
    public static int Apply(Inventory inventory, IReadOnlyList<ItemData> allItems)
    {
        if (inventory == null || allItems == null) return 0;

        int granted = 0;
        for (int i = 0; i < Items.Length; i++)
        {
            Entry entry = Items[i];
            ItemData item = FindItem(allItems, entry.itemId);
            if (item == null)
            {
                Debug.LogWarning("[Inventory] Стартовый предмет не найден в каталоге: " + entry.itemId);
                continue;
            }

            if (inventory.AddItem(item, entry.quantity)) granted++;
        }

        EquipStarterWeapon(inventory, allItems);
        return granted;
    }

    /// <summary>Экипирует sword_item из сетки в слот Weapon (если он ещё не надет).</summary>
    public static bool EquipStarterWeapon(Inventory inventory, IReadOnlyList<ItemData> allItems)
    {
        if (inventory == null || allItems == null) return false;

        ItemData sword = FindItem(allItems, StarterWeaponItemId);
        if (sword == null) return false;

        InventorySlot equipped = inventory.GetEquipped(EquipmentSlotType.Weapon);
        if (equipped != null && !equipped.IsEmpty && equipped.itemData == sword) return true;

        for (int i = 0; i < inventory.GetSlotCount(); i++)
        {
            InventorySlot slot = inventory.GetSlot(i);
            if (slot == null || slot.IsEmpty || slot.itemData != sword) continue;

            if (inventory.TryEquip(i, EquipmentSlotType.Weapon)) return true;
        }

        return false;
    }
}
