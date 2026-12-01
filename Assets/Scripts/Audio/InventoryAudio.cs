using UnityEngine;

/// <summary>
/// Инвентарь и лут: добавление предмета, экипировка, отказы, опустевший контейнер.
/// Вешается на Inventory; контейнеры находятся автоматически.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Inventory))]
public class InventoryAudio : MonoBehaviour
{
    private Inventory inventory;

    private void Awake()
    {
        inventory = GetComponent<Inventory>();
    }

    private void OnEnable()
    {
        if (inventory == null) return;
        inventory.OnItemAdded += HandleItemAdded;
        inventory.OnItemEquipped += HandleEquipped;
        inventory.OnItemUnequipped += HandleUnequipped;

        WorldLootContainer[] containers = FindObjectsByType<WorldLootContainer>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < containers.Length; i++)
            if (containers[i] != null) containers[i].OnEmptied += HandleEmptied;

        LootPickupController[] pickups = FindObjectsByType<LootPickupController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < pickups.Length; i++)
            if (pickups[i] != null) pickups[i].OnStatus += HandlePickupStatus;
    }

    private void OnDisable()
    {
        if (inventory != null)
        {
            inventory.OnItemAdded -= HandleItemAdded;
            inventory.OnItemEquipped -= HandleEquipped;
            inventory.OnItemUnequipped -= HandleUnequipped;
        }

        WorldLootContainer[] containers = FindObjectsByType<WorldLootContainer>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < containers.Length; i++)
            if (containers[i] != null) containers[i].OnEmptied -= HandleEmptied;

        LootPickupController[] pickups = FindObjectsByType<LootPickupController>(
            FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < pickups.Length; i++)
            if (pickups[i] != null) pickups[i].OnStatus -= HandlePickupStatus;
    }

    /// <summary>Только отказы: «нет места», «недостаточно», «нельзя».</summary>
    private void HandlePickupStatus(string message)
    {
        if (string.IsNullOrEmpty(message)) return;

        bool denied = message.IndexOf("нет места", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                      message.IndexOf("недостаточно", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                      message.IndexOf("нельзя", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                      message.IndexOf("Не удалось", System.StringComparison.OrdinalIgnoreCase) >= 0;

        if (denied) AudioService.EnsureExists().Play("ui.denied");
    }

    private void HandleItemAdded(ItemData item, int count)
    {
        AudioService.EnsureExists().Play("ui.item.add");
    }

    private void HandleEquipped(ItemData item, EquipmentSlotType slot)
    {
        AudioService.EnsureExists().Play("ui.equip");
    }

    private void HandleUnequipped(ItemData item, EquipmentSlotType slot)
    {
        AudioService.EnsureExists().Play("ui.equip", 0.7f);
    }

    private void HandleEmptied(WorldLootContainer container)
    {
        AudioService.EnsureExists().Play("world.chest.empty");
    }
}